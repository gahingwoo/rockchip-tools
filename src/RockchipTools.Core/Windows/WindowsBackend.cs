// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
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
    private readonly RemoteControlSource _control;
    private readonly object _countersGate = new();
    private readonly WifiFix _wifi;
    private readonly SshScript _ssh;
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
        _ssh = new SshScript(new ProgramRunner(false), Path.Combine(programFolder, "fixes"),
            Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        var store = new UpdateStore(userFolder);
        _control = new RemoteControlSource(_http, store, appVersion);
        _updates = new UpdateService(_machine, _http, store,
            _helper, new UserInstaller(), TrustedKeys.Manifest) { Control = () => _control.Current };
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
            ours.Add(new DriverInfo(id, d.Name ?? id, d.Ver!.ToString(), d.Ver.Date.ToString("yyyy-MM-dd"), "ok"));
        }
        return new Overview(
            new BoardInfo(board?.Id ?? "other", board?.Name ?? (_machine.Product.Length > 0 ? _machine.Product : "PC"),
                _machine.Soc ?? "-"),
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
    private IReadOnlyList<TemperatureReading> Zone(Counters c) =>
        c.Read(Zones).Where(z => z.Value > 0 && z.Instance != "_Total").Select(z =>
        {
            var name = z.Instance[(z.Instance.LastIndexOf('.') + 1)..].TrimEnd('_', ' ');
            return new TemperatureReading(z.Instance, name, (int)Math.Round((z.Value * 100) - 273150))
            {
                Place = ZoneNames.PlaceOf(_machine.Soc, name),
            };
        }).ToList();

    // "0,3" is core 3 of group 0. The lines keep their order when clocks change.
    private static int CoreOf(string instance) =>
        int.TryParse(instance[(instance.IndexOf(',') + 1)..], out var n) ? n : int.MaxValue;

    public Task<MonitorSample> GetMonitorSampleAsync(CancellationToken ct = default) => Task.Run(() =>
    {
        lock (_countersGate)
        {
            var c = Collected();
            double? One(string path) => c.Read(path) is { Count: > 0 } l ? l.Max(x => x.Value) : null;
            var clocks = c.Read(CpuClock).Where(x => !x.Instance.Contains("_Total", StringComparison.Ordinal)).ToList();
            // Cores that run at the same clock now are shown as one line.
            var clusters = clocks.GroupBy(x => Math.Round(x.Value)).OrderBy(g => g.Min(x => CoreOf(x.Instance))).Select(g =>
                new ClusterSample("CPU " + string.Join(", ", g.Select(x => x.Instance[(x.Instance.IndexOf(',') + 1)..])
                    .OrderBy(s => s.Length).ThenBy(s => s, StringComparer.Ordinal)), (long)(g.Key * 1_000_000))).ToList();
            var load = c.Read(CpuLoad).Where(x => x.Instance == "_Total").Select(x => (double?)x.Value).FirstOrDefault();
            return new MonitorSample(Zone(c), new CpuSample(load, clusters),
                new DeviceSample(One(GpuBusy), One(GpuClock) is double mhz and > 0 ? (long)(mhz * 1_000_000) : null),
                new DeviceSample(One(NpuBusy), null));
        }
    }, ct);

    // A report and the logs of the installers and of this program, in one zip
    // on the user's desktop.
    public Task<string> CollectDiagnosticsAsync(CancellationToken ct = default) => Task.Run(async () =>
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var data = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        var report = new System.Text.StringBuilder();
        void Section(string title) => report.Append("\n===== ").Append(title).Append('\n');

        report.Append("Rockchip Tools ").Append(_machine.AppVersion).Append(", ").Append(DateTime.Now.ToString("s")).Append('\n');
        var o = await GetOverviewAsync(ct).ConfigureAwait(false);
        Section("System");
        report.Append($"Board: {o.Board.Name} ({o.Board.Soc})\nFirmware: {o.Firmware.Version}, {o.Firmware.Build}\n");
        report.Append($"Windows: build {o.Windows.Build}, {o.Windows.Edition}\nUp for: {TimeSpan.FromMilliseconds(Environment.TickCount64):d\\.hh\\:mm}\n");
        foreach (var d in o.Disks) report.Append($"{d.Name} {d.FreeBytes >> 20} MB free of {d.SizeBytes >> 20} MB\n");
        Section("Temperatures");
        foreach (var t in o.Temperatures) report.Append($"{t.Name} {t.Place}: {t.Millicelsius / 1000.0:0.0} C\n");
        Section("Drivers in use");
        foreach (var d in o.Drivers) report.Append($"{d.Id} {d.Version} {d.Date} {d.Name}\n");
        var runner = new ProgramRunner(false);
        var system = Path.Combine(windows, "System32");
        foreach (var arguments in new[] { "/enum-devices /problem", "/enum-drivers" })
        {
            Section("pnputil " + arguments);
            await runner.RunAsync(Path.Combine(system, "pnputil.exe"), arguments, system,
                l => report.Append(l).Append('\n'), TimeSpan.FromMinutes(1)).ConfigureAwait(false);
        }

        var logs = new List<(string, string)>
        {
            (Path.Combine(_userFolder, "error.log"), "window-error.log"),
            (Path.Combine(windows, "INF", "setupapi.dev.log"), "setupapi.dev.log"),
            (Path.Combine(windows, "Logs", "woa-setupcomplete.log"), "woa-setupcomplete.log"),
            (Path.Combine(windows, "Logs", "woa-wifi-fix.log"), "woa-wifi-fix.log"),
            (Path.Combine(windows, "Logs", "woa-ssh-fix.log"), "woa-ssh-fix.log"),
            (Path.Combine(data, "RK3576", "drivers", "verify-bound.log"), "verify-bound.log"),
        };
        foreach (var name in new[] { "setup.log", "firstboot.log", "counters.log" })
            logs.Add((Path.Combine(data, "Rockchip Tools", name), "tools-" + name));
        if (_layout is not null) logs.Add((Path.Combine(_layout.Logs, "update.log"), "update.log"));

        var folder = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (!Directory.Exists(folder)) Directory.CreateDirectory(folder = _userFolder);
        var target = Path.Combine(folder, $"Rockchip-diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
        Diagnostics.Write(target, report.ToString(), logs);
        return target;
    }, ct);

    private static string SetupScript(string id) => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Setup", "Scripts",
        $"woa-{id}.ps1");

    // The Wi-Fi chip of the ROCK 4D has no driver the fix could put right.
    public Task<FixOffer> GetFixesAsync(CancellationToken ct = default) => Task.Run(() => new FixOffer(
        _machine.DriverBoard is not (null or "rock4d") && _wifi.IsThere && _helper.IsAvailable,
        File.Exists(SetupScript("selftest"))), ct);

    public async Task<WifiReport?> CheckWifiAsync(string language, CancellationToken ct = default) =>
        await Task.Run(() => _machine.DriverBoard is null or "rock4d" ? Task.FromResult<string?>(null) : _wifi.CheckAsync(language), ct)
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
            Programs.PowerShell(Environment.GetFolderPath(Environment.SpecialFolder.Windows)),
            $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\"" + (id == "selftest" ? " -Now" : "")) { UseShellExecute = true });
    }, ct);

    // The installer puts it next to the starter.
    private string MonitorExe => Path.Combine(_machine.ProgramFiles, AppLayout.FolderName, "rk-monitor.exe");

    private MonitorSettings MonitorSettings => new(_machine.CurrentUser, _machine.LocalMachine);

    public Task<MonitorOptions?> GetMonitorOptionsAsync(CancellationToken ct = default) =>
        Task.Run(() => File.Exists(MonitorExe) ? MonitorSettings.Read() : null, ct);

    public Task SetMonitorOptionsAsync(MonitorOptions options, CancellationToken ct = default) =>
        Task.Run(() => MonitorSettings.Write(options), ct);

    public Task ResetMonitorPlaceAsync(CancellationToken ct = default) => Task.Run(MonitorSettings.ResetPlace, ct);

    public Task ShowMonitorAsync(CancellationToken ct = default) => Task.Run(() =>
    {
        using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(MonitorExe) { UseShellExecute = false });
    }, ct);

    public Task<SshState?> GetSshAsync(CancellationToken ct = default) =>
        Task.Run(async () => SshState.Parse(await _ssh.StateAsync().ConfigureAwait(false)), ct);

    public Task<SshState?> ChangeSshAsync(SshChange change, string? key = null, CancellationToken ct = default) => Task.Run(async () =>
    {
        await using var client = new HelperClient(await _helper.StartAsync(ct).ConfigureAwait(false));
        return SshState.Parse(await client.SshAsync(change, key).ConfigureAwait(false));
    }, ct);

    public RemoteControl Control => _control.Current;

    public Task<bool> RefreshControlAsync(CancellationToken ct = default) => Task.Run(() => _control.RefreshAsync(ct), ct);

    public void CloseNotice() => _control.CloseNotice();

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
