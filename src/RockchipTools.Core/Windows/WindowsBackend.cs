// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;
using RockchipTools.Core.Update;

namespace RockchipTools.Core;

// The real one: everything is read from this Windows at the time of asking,
// as the normal user. What changes the system goes through the helper.
[SupportedOSPlatform("windows")]
public sealed class WindowsBackend : IToolBackend, IDisposable
{
    private const string Zones = @"\Thermal Zone Information(*)\High Precision Temperature";
    private const string CpuLoad = @"\Processor(*)\% Processor Time";
    private const string CpuClock = @"\Processor Information(*)\Processor Frequency";
    private const string GpuBusy = @"\RK3576 GPU(*)\% busy";
    private const string GpuClock = @"\RK3576 GPU(*)\Clock (MHz)";
    private const string NpuBusy = @"\RK3576 NPU(*)\% Busy Time";

    private readonly Machine _machine;
    private readonly AppLayout? _layout;
    private readonly string _userFolder;
    private readonly UpdateHttp _http;
    private readonly UpdateService _updates;
    private readonly SettingsService _settings;
    private readonly object _countersGate = new();
    private readonly WifiFix _wifi;
    private readonly HelperStarter _helper;
    private Counters? _counters;

    public WindowsBackend(string programFolder, string appVersion, string userFolder)
    {
        _machine = ReadMachine(appVersion);
        _layout = AppLayout.Of(programFolder, _machine.ProgramFiles);
        _userFolder = userFolder;
        _http = new UpdateHttp();
        _helper = new HelperStarter(_layout, programFolder);
        _wifi = new WifiFix(new ProgramRunner(false), Path.Combine(programFolder, "fixes"),
            Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        _updates = new UpdateService(_machine, _http, new UpdateStore(userFolder),
            _helper, new UserInstaller(), TrustedKeys.Manifest);
        _settings = new SettingsService(SettingsFile.LoadEmbedded(), _machine.LocalMachine,
            new RegistryDeviceLocator(_machine.LocalMachine), new RegistrySystemInfo(_machine.LocalMachine));
    }

    public static Machine ReadMachine(string appVersion) => new()
    {
        LocalMachine = new WindowsRegistry(),
        CurrentUser = new WindowsRegistry(RegistryHive.CurrentUser),
        InfFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF"),
        DriverStore = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            "System32", "DriverStore", "FileRepository"),
        ProgramFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        Arch = RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "arm64" : "x64",
        AppVersion = appVersion,
    };

    // Starts the program anew, in the version that is current now.
    public bool RestartApp()
    {
        if (_layout is null || !File.Exists(_layout.Starter)) return false;
        Process.Start(new ProcessStartInfo(_layout.Starter) { UseShellExecute = false, WorkingDirectory = _layout.Root });
        return true;
    }

    public Task<Overview> GetOverviewAsync(CancellationToken ct = default) => Task.Run(() =>
    {
        var board = _machine.Board;
        var drivers = _machine.Drivers();
        var ours = new List<DriverInfo>();
        foreach (var d in drivers.Where(d => d.InUse && d.Ver is not null && IsOurs(d)).OrderBy(d => d.Inf, StringComparer.OrdinalIgnoreCase))
        {
            var id = Path.GetFileNameWithoutExtension(d.Inf).ToLowerInvariant();
            ours.Add(new DriverInfo(id, id, d.Ver!.ToString(), d.Ver.Date.ToString("yyyy-MM-dd"), "ok"));
        }
        return new Overview(
            new BoardInfo(board?.Id ?? "other", board?.Name ?? (_machine.Product.Length > 0 ? _machine.Product : "PC"),
                board?.Soc ?? (_machine.DriverBoard is not null ? "RK3588" : "-")),
            new FirmwareInfo(_machine.FirmwareText, _machine.FirmwareDate),
            new WindowsInfo(_machine.WindowsBuild, _machine.WindowsEdition),
            ours, Temperatures(), Disks());
    }, ct);

    // The signer is not looked at: the devices these drivers are for exist
    // on Rockchip boards only.
    private bool IsOurs(InstalledDriver d)
    {
        try
        {
            var text = File.ReadAllText(Path.Combine(_machine.InfFolder, d.Oem));
            return text.Contains(@"ACPI\RKCP", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    private static IReadOnlyList<DiskInfo> Disks()
    {
        var list = new List<DiskInfo>();
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (d.DriveType == DriveType.Fixed && d.IsReady)
                    list.Add(new DiskInfo(d.Name.TrimEnd('\\'), d.TotalSize, d.AvailableFreeSpace, null));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return list;
    }

    private Counters Collected()
    {
        if (_counters is null)
        {
            _counters = new Counters(Zones, CpuLoad, CpuClock, GpuBusy, GpuClock, NpuBusy);
            Thread.Sleep(200);
        }
        _counters.Collect();
        return _counters;
    }

    private IReadOnlyList<TemperatureReading> Temperatures()
    {
        lock (_countersGate) return Zone(Collected());
    }

    // Tenths of a kelvin. 0 is a zone without a sensor.
    private static IReadOnlyList<TemperatureReading> Zone(Counters c) =>
        c.Read(Zones).Where(z => z.Value > 0 && z.Instance != "_Total").Select(z =>
        {
            var name = z.Instance[(z.Instance.LastIndexOf('.') + 1)..].TrimEnd('_', ' ');
            return new TemperatureReading(z.Instance, name, (int)Math.Round((z.Value * 100) - 273150));
        }).ToList();

    public Task<MonitorSample> GetMonitorSampleAsync(CancellationToken ct = default) => Task.Run(() =>
    {
        lock (_countersGate)
        {
            var c = Collected();
            double? One(string path) => c.Read(path) is { Count: > 0 } l ? l.Max(x => x.Value) : null;
            var clocks = c.Read(CpuClock).Where(x => !x.Instance.Contains("_Total", StringComparison.Ordinal)).ToList();
            // Cores that run at the same clock now are shown as one line.
            var clusters = clocks.GroupBy(x => Math.Round(x.Value)).OrderBy(g => g.Key).Select(g =>
                new ClusterSample("CPU " + string.Join(", ", g.Select(x => x.Instance[(x.Instance.IndexOf(',') + 1)..])
                    .OrderBy(s => s.Length).ThenBy(s => s, StringComparer.Ordinal)), (long)(g.Key * 1_000_000))).ToList();
            var load = c.Read(CpuLoad).Where(x => x.Instance == "_Total").Select(x => (double?)x.Value).FirstOrDefault();
            return new MonitorSample(Zone(c), new CpuSample(load, clusters),
                new DeviceSample(One(GpuBusy), One(GpuClock) is double mhz and > 0 ? (long)(mhz * 1_000_000) : null),
                new DeviceSample(One(NpuBusy), null), new FanSample(null, null));
        }
    }, ct);

    public Task<IReadOnlyList<SettingInfo>> GetSettingsAsync(CancellationToken ct = default) =>
        Task.Run<IReadOnlyList<SettingInfo>>(() => SettingsAdapter.List(_settings), ct);

    public Task<IReadOnlyList<BootEntry>> GetBootEntriesAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<BootEntry>>([]);

    public Task<IReadOnlyList<KnownProblem>> GetKnownProblemsAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<KnownProblem>>([]);

    public Task SetSettingAsync(string id, string value, CancellationToken ct = default) => NotThere();

    public Task SetDefaultBootEntryAsync(string id, CancellationToken ct = default) => NotThere();

    private static Task NotThere() =>
        Task.FromException(new BackendException(new BackendError("not_available", "This is not connected yet.")));

    // The logs of the installers and of this program, in one zip of the user.
    public Task<string> CollectLogsAsync(CancellationToken ct = default) => Task.Run(() =>
    {
        var data = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        var files = new List<string>
        {
            Path.Combine(_userFolder, "error.log"),
            Path.Combine(data, "Rockchip Tools", "setup.log"),
            Path.Combine(data, "RK3576", "setup.log"),
            Path.Combine(data, "RK3576", "drivers", "verify-bound.log"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF", "setupapi.dev.log"),
        };
        if (_layout is not null) files.Add(Path.Combine(_layout.Logs, "update.log"));
        Directory.CreateDirectory(_userFolder);
        var target = Path.Combine(_userFolder, "logs.zip");
        using var zip = new ZipArchive(File.Create(target), ZipArchiveMode.Create);
        foreach (var f in files.Where(File.Exists))
        {
            try
            {
                using var from = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var to = zip.CreateEntry(Path.GetFileName(Path.GetDirectoryName(f)) + "-" + Path.GetFileName(f)).Open();
                from.CopyTo(to);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return target;
    }, ct);

    private static string SetupScript(string id) => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Setup", "Scripts",
        id == "ssh" ? "woa-ssh-fix.ps1" : "woa-diag.ps1");

    public Task<FixOffer> GetFixesAsync(CancellationToken ct = default) => Task.Run(() => new FixOffer(
        _machine.DriverBoard is not null && _wifi.IsThere && _helper.IsAvailable,
        File.Exists(SetupScript("ssh")), File.Exists(SetupScript("diagnostics"))), ct);

    public async Task<WifiReport?> CheckWifiAsync(string language, CancellationToken ct = default) =>
        await Task.Run(() => _machine.DriverBoard is null ? Task.FromResult<string?>(null) : _wifi.CheckAsync(language), ct)
            .ConfigureAwait(false) is string json ? WifiReport.Parse(json) : null;

    public Task<WifiReport?> FixWifiAsync(string language, CancellationToken ct = default) => Task.Run(async () =>
    {
        await using var client = new HelperClient(await _helper.StartAsync(ct).ConfigureAwait(false));
        return WifiReport.Parse(await client.FixAsync("wifi", language).ConfigureAwait(false));
    }, ct);

    public Task RunFixScriptAsync(string id, CancellationToken ct = default) => Task.Run(() =>
    {
        var script = SetupScript(id);
        if (!File.Exists(script)) throw new BackendException(new BackendError("not_available", script));
        using var p = Process.Start(new ProcessStartInfo(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                "System32", "WindowsPowerShell", "v1.0", "powershell.exe"),
            $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\"") { UseShellExecute = true });
    }, ct);

    public Task<UpdateOptions> GetUpdateOptionsAsync(CancellationToken ct = default) => Task.Run(() => _updates.Options, ct);

    public Task SetUpdateOptionsAsync(UpdateOptions options, CancellationToken ct = default) =>
        Task.Run(() => _updates.Options = options, ct);

    public Task<UpdateOverview> GetUpdatesAsync(CheckMode mode, CancellationToken ct = default) =>
        Task.Run(() => _updates.GetAsync(mode, ct), ct);

    public Task<UpdatePreview> PreviewUpdatesAsync(IReadOnlyList<string> ids, CancellationToken ct = default) =>
        Task.Run(() => _updates.PreviewAsync(ids, ct), ct);

    public Task<UpdateResult> InstallUpdatesAsync(
        IReadOnlyDictionary<string, string> versions, IProgress<UpdateProgress>? progress, CancellationToken ct = default) =>
        Task.Run(() => _updates.InstallAsync(versions, progress, ct));

    public void Dispose()
    {
        lock (_countersGate) _counters?.Dispose();
        _http.Dispose();
    }
}
