// SPDX-License-Identifier: GPL-2.0-only
using RockchipTools.Core.Devices;
using RockchipTools.Core.Npu;
using RockchipTools.Core.Update;

namespace RockchipTools.Core;

// Fixed data for unit tests and for running the window on a PC that is
// not one of the boards.
public sealed class FakeBackend : IToolBackend
{
    public Overview Overview { get; set; } = new(
        new BoardInfo("tspi3m", "JLCLab (LCKFB) TaishanPi 3M", "RK3576"),
        new FirmwareInfo("0.7.0", "2026-12-24"),
        new WindowsInfo(22631, "Professional"),
        new List<DriverInfo>
        {
            new("maliwddm", "Mali-G52 graphics", "3.13.27.110", "2026-12-20", "ok"),
            new("rknpu", "Rockchip NPU", "0.4.2.0", "2026-12-17", "ok"),
        },
        new List<TemperatureReading>
        {
            new("TZ00", "TZ00", 48500) { Place = "soc_center" },
            new("TZ01", "TZ01", 51000) { Place = "big" },
        },
        new List<DiskInfo> { new("C:", 62537072640, 30000000000, null) });

    public UpdateOptions Options { get; set; } = UpdateOptions.Default;

    public UpdateOverview Updates { get; set; } = new(
    [
        new("app", UpdateStatus.UpToDate, "0.1.0", "0.1.0", 0, null, null),
        new("drivers", UpdateStatus.Available, "2026-12-13", "0.8.3", 5, null, "https://github.com/gahingwoo/woa-rockchip/releases/tag/0.8.3"),
        new("graphics", UpdateStatus.Available, "3.13.27.110", "3.13.28.844", 1, null, null),
        new("npu", UpdateStatus.UpToDate, "0.4.2.0", "0.4.2.0", 0, null, null),
        new("charsiu", UpdateStatus.NotInstalled, null, "0.4.0", 0, null, null),
        new("firmware", UpdateStatus.Manual, "0.6.3", "0.7.0", 0, "firmware_pc", "https://github.com/gahingwoo/edk2-rk3576/releases/tag/0.7.0"),
    ], new DateTimeOffset(2026, 12, 24, 9, 30, 0, TimeSpan.Zero), null);

    public UpdateResult? InstallResult { get; set; }

    public string LogsPath { get; set; } = @"C:\Users\user\Desktop\Rockchip-diagnostics-20261224-093000.zip";

    public BackendError? FailWith { get; set; }
    public List<string> Calls { get; } = new();

    private void Enter(string call)
    {
        Calls.Add(call);
        if (FailWith is not null) throw new BackendException(FailWith);
    }

    // A part of the overview that takes its time, by its name in Calls.
    public Dictionary<string, Task> Slow { get; } = [];

    private async Task<T> PartAsync<T>(string call, T value)
    {
        Enter(call);
        if (Slow.TryGetValue(call, out var wait)) await wait;
        return value;
    }

    public Task<SystemSummary> GetSystemAsync(CancellationToken ct = default) =>
        PartAsync("system", new SystemSummary(Overview.Board, Overview.Firmware, Overview.Windows));
    public Task<IReadOnlyList<DiskInfo>> GetDisksAsync(CancellationToken ct = default) => PartAsync("disks", Overview.Disks);
    public Task<IReadOnlyList<TemperatureReading>> GetTemperaturesAsync(CancellationToken ct = default) =>
        PartAsync("temperatures", Overview.Temperatures);
    public Task<IReadOnlyList<DriverInfo>> GetDriversAsync(CancellationToken ct = default) => PartAsync("drivers", Overview.Drivers);

    public KnownView Last { get; set; } = KnownView.Nothing;
    public Task<KnownView> GetLastAsync(CancellationToken ct = default) => Task.FromResult(Last);

    public FixOffer Fixes { get; set; } = new(true, true);
    public WifiReport? WifiCheck { get; set; } = new("needs-fix", false, ["files-missing", "device-error"], "");
    public WifiReport? WifiResult { get; set; } = new("fixed", false, ["files-missing"], "Wi-Fi works. 12 networks found.");

    public Task<FixOffer> GetFixesAsync(CancellationToken ct = default)
    { Enter("fixes"); return Task.FromResult(Fixes); }

    public Task<WifiReport?> CheckWifiAsync(string language, CancellationToken ct = default)
    { Enter("wifi check"); return Task.FromResult(WifiCheck); }

    public async Task<WifiReport?> FixWifiAsync(string language, CancellationToken ct = default)
    {
        Enter("wifi fix " + language);
        await Task.Delay(StepDelay * 10, ct);
        WifiCheck = null;
        return WifiResult;
    }

    public Task RunFixScriptAsync(string id, CancellationToken ct = default)
    { Enter("fix script " + id); return Task.CompletedTask; }

    public RemoteControl Control { get; set; } = RemoteControl.Empty;
    public Task<bool> RefreshControlAsync(CancellationToken ct = default) => Task.FromResult(false);
    public void CloseNotice() => Control = Control with { Notice = null };

    // Null: no monitor on this computer.
    public MonitorOptions? MonitorSettings { get; set; } = new(MonitorPlace.Desktop, false, true, true) { HasOpacity = true };
    public List<int?> MonitorOpacities { get; } = [];
    public int MonitorResets { get; private set; }
    public int MonitorShows { get; private set; }

    public Task<MonitorOptions?> GetMonitorOptionsAsync(CancellationToken ct = default) => Task.FromResult(MonitorSettings);

    public Task SetMonitorOptionsAsync(MonitorOptions options, CancellationToken ct = default)
    {
        MonitorSettings = options;
        return Task.CompletedTask;
    }

    public Task SetMonitorOpacityAsync(int? percent, CancellationToken ct = default)
    {
        if (FailWith is not null) throw new BackendException(FailWith);
        MonitorOpacities.Add(percent);
        if (MonitorSettings is { } s) MonitorSettings = s with { Opacity = percent };
        return Task.CompletedTask;
    }

    public Task ResetMonitorPlaceAsync(CancellationToken ct = default)
    {
        MonitorResets++;
        return Task.CompletedTask;
    }

    public Task ShowMonitorAsync(CancellationToken ct = default)
    {
        MonitorShows++;
        return Task.CompletedTask;
    }

    public SshState? Ssh { get; set; } = new(true, true, true, 22, null);

    public Task<SshState?> GetSshAsync(CancellationToken ct = default) => PartAsync("ssh", Ssh);

    public Task<SshState?> ChangeSshAsync(SshChange change, string? key = null, CancellationToken ct = default)
    {
        if (Ssh is not { } s) return Task.FromResult<SshState?>(null);
        var keys = s.Keys ?? [];
        Ssh = change switch
        {
            SshChange.On or SshChange.Fix => s with { Installed = true, On = true, Keys = keys, Error = null },
            SshChange.Off => s with { On = false, Keys = keys, Error = null },
            SshChange.PasswordOn => s with { Password = true, Keys = keys, Error = null },
            SshChange.PasswordOff when keys.Count == 0 => s with { Keys = keys, Error = "no_key" },
            SshChange.PasswordOff => s with { Password = false, Keys = keys, Error = null },
            SshChange.AddKey => s with { Keys = [.. keys, key!], Error = null },
            _ => s with { Keys = keys.Where(k => k != key).ToList(), Error = null },
        };
        return Task.FromResult<SshState?>(Ssh);
    }

    public Task<UpdateOptions> GetUpdateOptionsAsync(CancellationToken ct = default)
    { Enter("update options"); return Task.FromResult(Options); }

    public Task SetUpdateOptionsAsync(UpdateOptions options, CancellationToken ct = default)
    { Enter("update options set"); Options = options; return Task.CompletedTask; }

    public Task<UpdateOverview> GetUpdatesAsync(CheckMode mode, CancellationToken ct = default)
        => PartAsync($"updates {mode}", Updates);

    public Task<UpdatePreview> PreviewUpdatesAsync(IReadOnlyList<string> ids, CancellationToken ct = default)
    {
        Enter("update preview " + string.Join(' ', ids));
        return Task.FromResult(new UpdatePreview(ids.Select(Products.PackageOf).Distinct().Select(id =>
        {
            var item = Updates.Items.First(i => i.Id == id);
            return new PreviewItem(id, item.Installed, item.Available ?? "", 80293278, id is "drivers" or "firmware", id == "app",
                id == "drivers"
                    ? [new("GPU (Mali-G52)", "3.13.27.110", "3.13.28.844") { Dir = "maliwddm" },
                       new("Ethernet (GMAC)", "1.0.12.13", "1.0.12.23") { Dir = "dwc_eqos" },
                       new("Wi-Fi for Windows 11", null, "1.0.12.23") { Dir = "bcmwlwifi" }]
                    : []);
        }).ToList()));
    }

    public async Task<UpdateResult> InstallUpdatesAsync(
        IReadOnlyDictionary<string, string> versions, IProgress<UpdateProgress>? progress, CancellationToken ct = default)
    {
        Enter("update install " + string.Join(' ', versions.Keys));
        foreach (var id in versions.Keys)
        {
            for (var p = 0; p <= 100 && StepDelay > TimeSpan.Zero && !ct.IsCancellationRequested; p += 10)
            {
                progress?.Report(new UpdateProgress(id, "download", p, true));
                try { await Task.Delay(StepDelay, ct); }
                catch (OperationCanceledException) { }
            }
        }
        if (InstallResult is null && versions.ContainsKey(Products.Charsiu) && !ct.IsCancellationRequested) Npu = Npu with { HasDesktop = true };
        return InstallResult ?? new UpdateResult(
            versions.Keys.Select(id => new UpdateOutcome(id, ct.IsCancellationRequested ? "cancelled" : null, false)).ToList(),
            versions.ContainsKey("drivers") && !ct.IsCancellationRequested, false);
    }

    // Those of an RK3588, as the file has them.
    public HardwareState Hardware { get; set; } = new([.. SettingsFile.LoadEmbedded().Settings.Where(s => s.Chips.Contains("rk3588")).Select(s =>
        new HardwareSetting(s.Id, s.Page == "video_ai" ? HardwareSetting.Video : s.Page, s.Title, s.Description, s.Values, null,
            s.Id == "gpu.usbc_dp" ? null : s.Defaults[0].Value, s.InForceMap.Count > 0 ? s.Defaults[0].Value : null))], false, true,
        new NpuInfo(DeviceState.Works, 0, "8.12.15.369", 3));
    public string? HardwareError { get; set; }

    public Task<HardwareState> GetHardwareAsync(CancellationToken ct = default) => Task.FromResult(Hardware);

    public Task SetHardwareAsync(IReadOnlyDictionary<string, long?> values, CancellationToken ct = default)
    {
        Enter("hardware " + string.Join(' ', values.Select(v => $"{v.Key}={v.Value?.ToString() ?? "default"}")));
        if (HardwareError is not null) throw new UpdateException(HardwareError);
        Hardware = Hardware with { Settings = [.. Hardware.Settings.Select(s => values.TryGetValue(s.Id, out var v) ? s with { Stored = v } : s)] };
        return Task.CompletedTask;
    }

    public uint? Trial { get; set; }
    public Task<uint?> GetDisplayTrialAsync(CancellationToken ct = default) => Task.FromResult(Trial);
    public Task AnswerDisplayTrialAsync(uint trial, uint answer, CancellationToken ct = default)
    { Enter($"trial {trial} {answer}"); return Task.CompletedTask; }

    public OtherBoardStatus? OtherBoard { get; set; }
    // The next setup or removal ends with this.
    public UpdateOutcome? OtherBoardOutcome { get; set; }

    public Task<OtherBoardStatus?> GetOtherBoardAsync(CancellationToken ct = default) => Task.FromResult(OtherBoard);

    public async Task PrepareOtherBoardAsync(string change, CancellationToken ct = default)
    {
        Enter("other board prepare " + change);
        await Task.Delay(StepDelay, ct);
        if (OtherBoardOutcome is { Error: string bad }) throw new UpdateException(bad);
        OtherBoard = change == "signing" ? OtherBoard! with { Last = "signing", Waits = true } : OtherBoard! with { Hibernation = false };
    }

    public Task<UpdateOutcome> SetUpOtherBoardAsync(bool table, IProgress<UpdateProgress>? progress, CancellationToken ct = default) =>
        ChangeOtherAsync(table ? "table" : "plain", "install", progress);

    public Task<UpdateOutcome> RemoveOtherBoardAsync(IProgress<UpdateProgress>? progress, CancellationToken ct = default) =>
        ChangeOtherAsync("removed", "remove", progress);

    private async Task<UpdateOutcome> ChangeOtherAsync(string change, string step, IProgress<UpdateProgress>? progress)
    {
        Enter("other board " + change);
        for (var p = 0; p <= 100 && StepDelay > TimeSpan.Zero; p += 10)
        {
            progress?.Report(new UpdateProgress(Products.Drivers, p < 50 ? "download" : step, p, false));
            await Task.Delay(StepDelay);
        }
        if (OtherBoardOutcome is { Error: not null } bad) return bad;
        OtherBoard = OtherBoard! with { Last = change, Waits = true };
        return new UpdateOutcome(Products.Drivers, null, false);
    }

    private static DriverDevice Device(string id, string name, string? inf, string? version, uint flags = 0, uint problem = 0) =>
        new(id, name, inf, version, null, DeviceRules.Of(inf, null, id), flags, new DeviceNode(problem == 0, problem));

    public bool HasNpu { get; set; } = true;
    public NpuOverview Npu { get; set; } = new(new NpuInfo(DeviceState.Works, 0, "1.10.16.24", 3), 51000, true, false,
    [
        new("Llama-3.2-1B-Instruct-Q4_0", @"C:\m\Llama-3.2-1B-Instruct-Q4_0.gguf", 2791728742, true),
        new("Qwen3-0.6B-Q4_0", @"C:\m\Qwen3-0.6B-Q4_0.gguf", 1073741824, false),
    ], 21474836480);
    public NpuInfo? NpuFound { get; set; }
    // The next test or removal ends with this.
    public string? NpuError { get; set; }
    public NpuSpeed Speed { get; set; } = new(27.93, true);

    public Task<NpuOverview> GetNpuAsync(CancellationToken ct = default) => PartAsync("npu", Npu);
    public Task<NpuInfo?> FindNpuAsync(CancellationToken ct = default) => PartAsync("npu find", NpuFound);

    public async Task<NpuSpeed?> TestNpuAsync(string model, CancellationToken ct = default)
    {
        Enter("npu test " + model);
        try { await Task.Delay(StepDelay * 10, ct); }
        catch (OperationCanceledException) { return null; }
        return NpuError is null ? Speed : throw new UpdateException(NpuError);
    }

    public Task RemoveModelAsync(string model, CancellationToken ct = default)
    {
        Enter("npu remove " + model);
        if (NpuError is not null) throw new UpdateException(NpuError);
        Npu = Npu with { Models = [.. Npu.Models.Where(m => m.Path != model)] };
        return Task.CompletedTask;
    }

    public NpuServer Server { get; set; } = NpuServer.Off;
    public Task<NpuServer> GetServerAsync(CancellationToken ct = default) => PartAsync("npu server", Server);

    public async Task<NpuServer> StartServerAsync(string model, CancellationToken ct = default)
    {
        Enter("npu serve " + model);
        try { await Task.Delay(StepDelay * 5, ct); }
        catch (OperationCanceledException) { return Server; }
        if (NpuError is not null) throw new UpdateException(NpuError);
        return Server = new NpuServer(ServerState.Ours, Npu.Models.First(m => m.Path == model).Name);
    }

    public Task<NpuServer> StopServerAsync(CancellationToken ct = default)
    { Enter("npu serve off"); return Task.FromResult(Server = NpuServer.Off); }

    public void OpenDesktop() => Enter("npu desktop");
    public void OpenConsole() => Enter("npu console");

    public DeviceOverview Devices { get; set; } = new(
    [
        Device(@"ACPI\RKCP7402\0", "Mali-G52 graphics", "maliwddm.inf", "3.13.27.110", ConfigFlags.Disabled, 22),
        Device(@"ACPI\RKCP6543\0", "Ethernet (GMAC)", "dwc_eqos.inf", "1.0.12.23"),
        Device(@"ACPI\RKCP0D40\0", "eMMC host", "dwcsdhc.inf", "22.44.52.232"),
        Device(@"ACPI\RKCP3576\0", "Rockchip NPU", "rknpu.inf", "0.4.2.0", problem: 10),
        Device(@"ACPI\RKCP9271\0", "Touch screen", "gt9271.inf", "1.0.12.20", ConfigFlags.Reinstall),
    ], new GraphicsOff("guard", "dwm", "3.13.27.110", new DateTimeOffset(2026, 12, 29, 9, 30, 0, TimeSpan.Zero)));

    // The next change of a device ends with this.
    public string? DeviceError { get; set; }

    public Task<DeviceOverview> GetDevicesAsync(CancellationToken ct = default) => PartAsync("devices", Devices);

    public Task TurnDeviceAsync(string id, bool on, CancellationToken ct = default)
    {
        Enter($"turn {(on ? "on" : "off")} {id}");
        if (DeviceError is not null) throw new UpdateException(DeviceError);
        Devices = new DeviceOverview(Devices.Devices.Select(d => d.Id == id
            ? d with { Flags = on ? d.Flags & ~ConfigFlags.Disabled : d.Flags | ConfigFlags.Disabled } : d).ToList(), null);
        return Task.CompletedTask;
    }

    public async Task ReinstallDevicesAsync(IReadOnlyList<string> ids, IProgress<UpdateProgress>? progress, CancellationToken ct = default)
    {
        Enter("reinstall " + string.Join(' ', ids));
        for (var p = 0; p <= 100 && StepDelay > TimeSpan.Zero; p += 10)
        {
            progress?.Report(new UpdateProgress(Products.Drivers, "install", p, false));
            await Task.Delay(StepDelay, ct);
        }
        if (DeviceError is not null) throw new UpdateException(DeviceError);
        Devices = new DeviceOverview(Devices.Devices.Select(d => ids.Contains(d.Id)
            ? d with { Flags = (d.Flags & ~ConfigFlags.Disabled) | ConfigFlags.Reinstall } : d).ToList(), null);
    }

    // For --demo, so that the progress can be seen.
    public TimeSpan StepDelay { get; set; }

    public Task<string> CollectDiagnosticsAsync(bool full, CancellationToken ct = default)
    { Enter(full ? "diagnostics full" : "diagnostics"); return Task.FromResult(LogsPath); }
}
