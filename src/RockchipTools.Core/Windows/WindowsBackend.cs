// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;
using RockchipTools.Core.Devices;
using RockchipTools.Core.Npu;
using RockchipTools.Core.Update;

namespace RockchipTools.Core;

// The real one: everything is read from this Windows at the time of asking,
// as the normal user. What changes the system goes through the helper.
[SupportedOSPlatform("windows")]
public sealed class WindowsBackend : IToolBackend, IDisposable
{
    private const string Zones = @"\Thermal Zone Information(*)\High Precision Temperature";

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
    private readonly LastView _last;
    private readonly DriverService _devices;
    private readonly OtherBoard _other;
    private readonly HardwareSettings _hardware;
    private readonly Charsiu _charsiu;
    private readonly CharsiuServer _server;
    private Counters? _counters;

    public WindowsBackend(string programFolder, string appVersion, string userFolder)
    {
        var store = new UpdateStore(userFolder);
        _http = new UpdateHttp();
        RemoteControlSource? control = null;
        var machine = ReadMachine(appVersion, () => control?.Current.IsOpen(RemoteControl.AnyRk3576) ?? false);
        _control = control = new RemoteControlSource(_http, store, appVersion, () => LocalFeatures.Read(machine.LocalMachine), () => machine.KnownAs);
        _machine = machine;
        _layout = AppLayout.Of(programFolder, _machine.ProgramFiles);
        _userFolder = userFolder;
        _helper = new HelperStarter(_layout, programFolder);
        _wifi = new WifiFix(new ProgramRunner(false) { InBackground = true }, Path.Combine(programFolder, "fixes"),
            Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        _ssh = new SshScript(new ProgramRunner(false), Path.Combine(programFolder, "fixes"),
            Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        _last = new LastView(userFolder, () => $"{appVersion}|{_machine.Product}|{_machine.FirmwareText}|{_machine.WindowsBuild}");
        _updates = new UpdateService(_machine, _http, store,
            _helper, TrustedKeys.Manifest) { Control = () => _control.Current };
        _devices = new DriverService(_machine, _layout, new DeviceNodes(), _helper, _updates);
        _hardware = new HardwareSettings(_machine);
        _server = new CharsiuServer(userFolder);
        _charsiu = Charsiu.Of(Environment.GetEnvironmentVariable, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        _other = new OtherBoard(_machine, _layout, new DeviceNodes(), _helper, _updates);
    }

    // Without takesOtherRk3576 such a board is none of ours.
    public static Machine ReadMachine(string appVersion, Func<bool>? takesOtherRk3576 = null) => new()
    {
        TakesOtherRk3576 = takesOtherRk3576 ?? (() => false),
        LocalMachine = new WindowsRegistry(),
        CurrentUser = new WindowsRegistry(RegistryHive.CurrentUser),
        InfFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF"),
        DriverStore = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            "System32", "DriverStore", "FileRepository"),
        SystemDrive = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)),
        AcpiTable = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "acpitabl.dat"),
        ProgramFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        Arch = RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "arm64" : "x64",
        AppVersion = appVersion,
        Memory = new InfMemory(),
    };

    // The chip of a board whose name does not say it (rktool status, settings).
    public string? OtherChip => _machine.DriverBoard == Boards.OtherRk3576 ? Boards.OtherRk3576 : null;

    // Starts the program anew, in the version that is current now.
    public bool RestartApp()
    {
        if (_layout is null || !File.Exists(_layout.Starter)) return false;
        Process.Start(new ProcessStartInfo(_layout.Starter) { UseShellExecute = false, WorkingDirectory = _layout.Root });
        return true;
    }

    public Task<KnownView> GetLastAsync(CancellationToken ct = default) => Task.Run(() => _last.Read(), ct);

    public Task<SystemSummary> GetSystemAsync(CancellationToken ct = default) => Task.Run(() =>
    {
        var board = _machine.Board;
        return new SystemSummary(
            new BoardInfo(board?.Id ?? "other", board?.Name ?? (_machine.Product.Length > 0 ? _machine.Product : "PC"),
                _machine.Soc ?? "-"),
            new FirmwareInfo(_machine.FirmwareText, _machine.FirmwareDate),
            new WindowsInfo(_machine.WindowsBuild, _machine.WindowsEdition));
    }, ct);

    public Task<IReadOnlyList<DiskInfo>> GetDisksAsync(CancellationToken ct = default) => Task.Run(() => Disks(), ct);

    public Task<IReadOnlyList<TemperatureReading>> GetTemperaturesAsync(CancellationToken ct = default) => Task.Run(() => Temperatures(), ct);

    public Task<IReadOnlyList<DriverInfo>> GetDriversAsync(CancellationToken ct = default) => Task.Run<IReadOnlyList<DriverInfo>>(() =>
    {
        var ours = new List<DriverInfo>();
        foreach (var d in _machine.Drivers().Where(d => d.InUse && d.Ver is not null && d.IsForRockchip).OrderBy(d => d.Inf, StringComparer.OrdinalIgnoreCase))
        {
            var id = Path.GetFileNameWithoutExtension(d.Inf).ToLowerInvariant();
            ours.Add(new DriverInfo(id, d.Name ?? id, d.Ver!.ToString(), d.Ver.Date.ToString("yyyy-MM-dd"), "ok"));
        }
        _last.Write(ours);
        return ours;
    }, ct);

    private async Task<Overview> OverviewAsync(CancellationToken ct)
    {
        var s = await GetSystemAsync(ct).ConfigureAwait(false);
        return new Overview(s.Board, s.Firmware, s.Windows, await GetDriversAsync(ct).ConfigureAwait(false), Temperatures(), Disks());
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
            _counters = new Counters(Zones);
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

    // A report and the logs of the installers and of this program, in one zip
    // on the user's desktop. Without "full" names are masked, and what cannot be
    // masked (the log of Windows as a file, dumps) stays out.
    public Task<string> CollectDiagnosticsAsync(bool full, CancellationToken ct = default) => Task.Run(async () =>
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var data = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        var report = new System.Text.StringBuilder();
        void Section(string title) => report.Append("\n===== ").Append(title).Append('\n');

        report.Append("Rockchip Tools ").Append(_machine.AppVersion).Append(", ").Append(DateTime.Now.ToString("s")).Append('\n');
        var o = await OverviewAsync(ct).ConfigureAwait(false);
        Section("System");
        report.Append($"Board: {o.Board.Name} ({o.Board.Soc})\nFirmware: {o.Firmware.Version}, {o.Firmware.Build}\n");
        report.Append($"Windows: build {o.Windows.Build}, {o.Windows.Edition}\nMemory: {GC.GetGCMemoryInfo().TotalAvailableMemoryBytes >> 20} MB\nUp for: {TimeSpan.FromMilliseconds(Environment.TickCount64):d\\.hh\\:mm}\n");
        foreach (var d in o.Disks) report.Append($"{d.Name} {d.FreeBytes >> 20} MB free of {d.SizeBytes >> 20} MB\n");
        Section("Temperatures");
        foreach (var t in o.Temperatures) report.Append($"{t.Name} {t.Place}: {t.Millicelsius / 1000.0:0.0} C\n");
        Section("Drivers in use");
        foreach (var d in o.Drivers) report.Append($"{d.Id} {d.Version} {d.Date} {d.Name}\n");
        Section("Devices with these drivers");
        foreach (var d in _devices.Get().Devices)
            report.Append($"{d.Id} {d.State} {(d.Node?.Problem is > 0 and var p ? $"problem {p} " : "")}flags {d.Flags:x} {d.Inf} {d.Version} {d.Name}\n");
        if (_other.Get() is OtherBoardStatus other)
        {
            Section("Board of others");
            report.Append($"GPU {other.Gpu}, video {other.Video}, from the table {other.FromTable}, last {other.Last}, waits {other.Waits}, open {Control.IsOpen(RemoteControl.AnyRk3588)}, acpitabl.dat {File.Exists(_machine.AcpiTable)}\n");
        }
        Section("Graphics guard");
        var g = GetGuard();
        report.Append($"open {g.Open}, good {g.State.Good}, acted {g.State.Acted}, off {g.State.Off}, fails {g.State.Fails}, crashes {g.State.Crashes}\n");
        report.Append($"The last end of Windows: {(g.End.Unclean ? "not clean" : "clean")}, crash {g.End.Code:x}\ndwm.exe ended {g.DwmEnds.Count} times, the last ones (UTC):\n");
        foreach (var e in g.DwmEnds.Take(20)) report.Append($"{e.Time:s} {e.Source}\n");
        var runner = new ProgramRunner(false);
        var system = Path.Combine(windows, "System32");
        Section("Monitors");
        var monitors = await DiagnosticFiles.MonitorsAsync(_machine.LocalMachine, runner, system, report).ConfigureAwait(false);
        Section("Crash dumps");
        var dumps = DiagnosticFiles.Dumps(windows, report);
        var whole = full ? dumps : [];
        Section("System event log");
        var events = Path.Combine(Path.GetTempPath(), $"rktools-{Guid.NewGuid():N}.evtx");
        if (full && await DiagnosticFiles.EventsAsync(events, runner, system, report).ConfigureAwait(false)) whole.Add((events, "System.evtx"));
        var texts = new List<(string, string)>();
        if (EventLogText.Read(DiagnosticFiles.Days, report) is string text) texts.Add(("events.txt", text));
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
        if (_layout is not null)
        {
            logs.Add((Path.Combine(_layout.Logs, "update.log"), "update.log"));
            logs.Add((Path.Combine(_layout.Logs, "graphics-guard.log"), "graphics-guard.log"));
            logs.Add((new GuardStore(_layout).File, "graphics-guard.json"));
        }

        var folder = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (!Directory.Exists(folder)) Directory.CreateDirectory(folder = _userFolder);
        var target = Path.Combine(folder, $"Rockchip-diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
        var masker = full ? null : new Masker(DiagnosticFiles.Names(_machine.LocalMachine, o.Drivers.Select(d => $"{d.Version}").ToList()));
        try { Diagnostics.Write(target, report.ToString(), logs, whole, monitors, texts, masker); }
        finally { DiagnosticFiles.Remove(events); }
        return target;
    }, ct);

    private static string SetupScript(string id) => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Setup", "Scripts",
        $"woa-{id}.ps1");

    public Task<FixOffer> GetFixesAsync(CancellationToken ct = default) => Task.Run(() => new FixOffer(
        _machine.HasWifiFix && _wifi.IsThere && _helper.IsAvailable,
        File.Exists(SetupScript("selftest"))), ct);

    public async Task<WifiReport?> CheckWifiAsync(string language, CancellationToken ct = default) =>
        await Task.Run(() => _machine.HasWifiFix ? _wifi.CheckAsync(language) : Task.FromResult<string?>(null), ct)
            .ConfigureAwait(false) is string json ? WifiReport.Parse(json) : null;

    public Task<WifiReport?> FixWifiAsync(string language, CancellationToken ct = default) => Task.Run(async () =>
    {
        if (!_machine.HasWifiFix) return null;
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
        Task.Run(() => File.Exists(MonitorExe) ? MonitorSettings.Read(MonitorHasOpacity()) : null, ct);

    private sealed record MonitorFile(DateTime Written, bool HasOpacity);
    private MonitorFile? _monitorFile;

    // Asked every second while its page is open, so the file is read once.
    private bool MonitorHasOpacity()
    {
        var written = File.GetLastWriteTimeUtc(MonitorExe);
        if (_monitorFile is { } known && known.Written == written) return known.HasOpacity;
        var v = FileVersionInfo.GetVersionInfo(MonitorExe);
        return (_monitorFile = new(written, MonitorSettings.KnowsOpacity(v.FileMajorPart, v.FileMinorPart))).HasOpacity;
    }

    public Task SetMonitorOpacityAsync(int? percent, CancellationToken ct = default) =>
        Task.Run(() => MonitorSettings.WriteOpacity(percent), ct);

    public Task SetMonitorOptionsAsync(MonitorOptions options, CancellationToken ct = default) =>
        Task.Run(() => MonitorSettings.Write(options), ct);

    public Task ResetMonitorPlaceAsync(CancellationToken ct = default) => Task.Run(MonitorSettings.ResetPlace, ct);

    public Task ShowMonitorAsync(CancellationToken ct = default) => Task.Run(() =>
    {
        using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(MonitorExe) { UseShellExecute = false });
    }, ct);

    public Task<SshState?> GetSshAsync(CancellationToken ct = default) =>
        Task.Run(async () =>
        {
            var state = SshReader.Read() ?? SshState.Parse(await _ssh.StateAsync().ConfigureAwait(false));
            if (state is not null) _last.Write(state);
            return state;
        }, ct);

    public Task<SshState?> ChangeSshAsync(SshChange change, string? key = null, CancellationToken ct = default) => Task.Run(async () =>
    {
        await using var client = new HelperClient(await _helper.StartAsync(ct).ConfigureAwait(false));
        var state = SshState.Parse(await client.SshAsync(change, key).ConfigureAwait(false));
        if (state is not null) _last.Write(state);
        return state;
    }, ct);

    public RemoteControl Control => _control.Current;

    public Task<bool> RefreshControlAsync(CancellationToken ct = default) => Task.Run(() => _control.RefreshAsync(ct), ct);

    public void CloseNotice() => _control.CloseNotice();

    public Task<UpdateOptions> GetUpdateOptionsAsync(CancellationToken ct = default) => Task.Run(() => _updates.Options, ct);

    public Task SetUpdateOptionsAsync(UpdateOptions options, CancellationToken ct = default) =>
        Task.Run(() => _updates.Options = options, ct);

    public Task<UpdateOverview> GetUpdatesAsync(CheckMode mode, CancellationToken ct = default) =>
        Task.Run(async () =>
        {
            var o = await _updates.GetAsync(mode, ct).ConfigureAwait(false);
            _last.Write(o);
            return o;
        }, ct);

    public Task<UpdatePreview> PreviewUpdatesAsync(IReadOnlyList<string> ids, CancellationToken ct = default) =>
        Task.Run(() => _updates.PreviewAsync(ids, ct), ct);

    public Task<UpdateResult> InstallUpdatesAsync(
        IReadOnlyDictionary<string, string> versions, IProgress<UpdateProgress>? progress, CancellationToken ct = default) =>
        Task.Run(() => _updates.InstallAsync(versions, progress, ct));

    public Task<HardwareState> GetHardwareAsync(CancellationToken ct = default) => Task.Run(() => new HardwareState(_hardware.Read(),
        _layout is not null && new DisplayTrial(_layout).WasTakenBack,
        !File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "vulkan-1.dll")),
        // The page about it says more.
        Control.IsOpen(RemoteControl.HardwareNpu) && !Control.IsOpen(RemoteControl.NpuPage) ? NpuInfo.Of(_machine, new DeviceNodes()) : null), ct);

    public Task SetHardwareAsync(IReadOnlyDictionary<string, long?> values, CancellationToken ct = default) =>
        values.Keys.Any(id => !Control.IsOpen(id)) ? throw new UpdateException("closed") : Task.Run(async () =>
        {
            await using var client = new HelperClient(await _helper.StartAsync(ct).ConfigureAwait(false));
            if (await client.SettingsAsync(values).ConfigureAwait(false) is string code) throw new UpdateException(code);
        }, ct);

    // Not before the restart: there is nothing to look at yet.
    public Task<uint?> GetDisplayTrialAsync(CancellationToken ct = default) => Task.Run(() =>
        _layout is not null && new DisplayTrial(_layout).Read() is { Starts: > 0 } t ? t.Id : (uint?)null, ct);

    public Task AnswerDisplayTrialAsync(uint trial, uint answer, CancellationToken ct = default) =>
        Task.Run(() => TrialAnswer.Say(_machine.CurrentUser, trial, answer), ct);

    // The window opens once by itself at the next sign-in.
    private void OpenAfterRestart()
    {
        if (_layout is null) return;
        try
        {
            using var run = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\RunOnce");
            run.SetValue("Rockchip Tools", $"\"{_layout.Starter}\"");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public Task<OtherBoardStatus?> GetOtherBoardAsync(CancellationToken ct = default) => Task.Run(_other.Get, ct);

    public Task PrepareOtherBoardAsync(string change, CancellationToken ct = default) =>
        !Control.IsOpen(RemoteControl.AnyRk3588) ? throw new UpdateException("closed") : Task.Run(async () =>
        {
            await _other.PrepareAsync(change, ct).ConfigureAwait(false);
            // To go on there.
            if (change == "signing") OpenAfterRestart();
        }, ct);

    public Task<UpdateOutcome> SetUpOtherBoardAsync(bool table, IProgress<UpdateProgress>? progress, CancellationToken ct = default) =>
        Control.IsOpen(RemoteControl.AnyRk3588) ? Task.Run(() => _other.SetUpAsync(table, progress, ct)) : throw new UpdateException("closed");

    // Always: who set it up must get rid of it, also when that is closed by now.
    public Task<UpdateOutcome> RemoveOtherBoardAsync(IProgress<UpdateProgress>? progress, CancellationToken ct = default) =>
        Task.Run(() => _other.RemoveAsync(progress, ct));

    public bool HasNpu => _machine.HasNpu;

    private string? CharsiuScript => _layout is not null && Path.Combine(_layout.Root, "npu", Charsiu.Script) is var file && File.Exists(file) ? file : null;

    public Task<NpuOverview> GetNpuAsync(CancellationToken ct = default) => Task.Run(() => new NpuOverview(
        NpuInfo.Of(_machine, new DeviceNodes()),
        Temperatures().FirstOrDefault(t => t.Place == "npu")?.Millicelsius,
        CharsiuScript is not null, _machine.CharsiuProgram is not null, _charsiu.Models(), _charsiu.FreeBytes())
        { DesktopShares = ReleaseVersion.Parse(_machine.CharsiuVersion) is { } v && v.CompareTo(ReleaseVersion.Parse("0.4.3")!) >= 0 }, ct);

    public Task<NpuInfo?> FindNpuAsync(CancellationToken ct = default) => Task.Run(() => NpuInfo.Of(_devices.Get().Devices, _machine.Soc), ct);

    private async Task<(int Code, List<string> Lines)> CharsiuAsync(string words, TimeSpan limit, CancellationToken ct)
    {
        var script = CharsiuScript ?? throw new UpdateException("no_charsiu");
        var lines = new List<string>();
        var code = await new ProgramRunner(false) { Stop = ct }.RunAsync(
            Programs.PowerShell(Environment.GetFolderPath(Environment.SpecialFolder.Windows)), Charsiu.Arguments(script, words),
            Path.GetDirectoryName(script)!, lines.Add, limit).ConfigureAwait(false);
        return (code, lines);
    }

    // Two models at once do not fit into the memory of a board.
    private static void NothingElseRuns()
    {
        foreach (var name in new[] { "charsiu_run", "charsiu_serve" })
        {
            var running = Process.GetProcessesByName(name);
            foreach (var p in running) p.Dispose();
            if (running.Length > 0) throw new UpdateException("npu_busy");
        }
    }

    public Task<NpuSpeed?> TestNpuAsync(string model, CancellationToken ct = default) => Task.Run(async () =>
    {
        var path = _charsiu.Known(model);
        NothingElseRuns();
        var (code, lines) = await CharsiuAsync(Charsiu.TestWords(path), TimeSpan.FromMinutes(20), ct).ConfigureAwait(false);
        if (ct.IsCancellationRequested) return null;
        return (code == 0 ? Charsiu.Speed(lines) : null) ?? throw new UpdateException("test_failed", string.Join(" | ", lines.TakeLast(5)));
    });

    public Task RemoveModelAsync(string model, CancellationToken ct = default) => Task.Run(async () =>
    {
        var path = _charsiu.Known(model);
        NothingElseRuns();
        var (code, lines) = await CharsiuAsync(Charsiu.RemoveWords(path), TimeSpan.FromMinutes(2), ct).ConfigureAwait(false);
        if (code != 0 || File.Exists(path)) throw new UpdateException("model_stays", string.Join(" | ", lines.TakeLast(3)));
    }, ct);

    public Task<NpuServer> GetServerAsync(CancellationToken ct = default) => _server.LookAsync(ct);

    public Task<NpuServer> StartServerAsync(string model, CancellationToken ct = default) => Task.Run(async () =>
    {
        var path = _charsiu.Known(model);
        var script = CharsiuScript ?? throw new UpdateException("no_charsiu");
        if ((await _server.LookAsync(CancellationToken.None).ConfigureAwait(false)).State != ServerState.Off) throw new UpdateException("port_taken");
        NothingElseRuns();
        return await _server.StartAsync(script, path, ct).ConfigureAwait(false);
    });

    public Task<NpuServer> StopServerAsync(CancellationToken ct = default) => Task.Run(async () =>
    {
        _server.Stop();
        return await _server.LookAsync(ct).ConfigureAwait(false);
    }, ct);

    public void OpenDesktop()
    {
        var program = _machine.CharsiuProgram ?? throw new UpdateException("no_desktop");
        Process.Start(new ProcessStartInfo(program) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(program)! })?.Dispose();
    }

    public void OpenConsole()
    {
        var command = Path.Combine(Path.GetDirectoryName(CharsiuScript ?? throw new UpdateException("no_charsiu"))!, "bin", "charsiu.cmd");
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe"), $"/k \"{command}\"")
            { UseShellExecute = true, WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) })?.Dispose();
    }

    public Task<DeviceOverview> GetDevicesAsync(CancellationToken ct = default) => Task.Run(_devices.Get, ct);

    public Task TurnDeviceAsync(string id, bool on, CancellationToken ct = default) => Task.Run(() => _devices.ChangeAsync(id, on, ct), ct);

    public Task ReinstallDevicesAsync(IReadOnlyList<string> ids, IProgress<UpdateProgress>? progress, CancellationToken ct = default) =>
        Task.Run(() => _devices.ReinstallAsync(ids, progress, ct));

    // What the graphics guard knows and would see, for the report and rktool.
    public (GuardState State, LastEnd End, IReadOnlyList<DwmEnd> DwmEnds, bool Open) GetGuard() => (
        _layout is null ? new GuardState() : new GuardStore(_layout).Read(),
        GuardEvents.End(EventLogText.Newest("System", GuardEvents.StartQuery, 20)),
        EventLogText.Newest("Application", GuardEvents.DwmQuery(0), 200).Select(GuardEvents.Dwm).OfType<DwmEnd>().ToList(),
        Control.IsOpen(RemoteControl.GraphicsGuard));

    public void Dispose()
    {
        lock (_countersGate) _counters?.Dispose();
        _http.Dispose();
    }
}
