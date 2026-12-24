// SPDX-License-Identifier: GPL-2.0-only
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
            new("maliwddm", "Mali graphics", "1.0.0.0", "2026-12-20", "ok"),
            new("rknpu", "NPU", "1.0.0.0", "2026-12-17", "ok"),
        },
        new List<TemperatureReading>
        {
            new("soc", "SoC", 48500),
            new("gpu", "GPU", 47000),
        },
        new List<DiskInfo> { new("eMMC", 62537072640, 30000000000, "emmc") });

    public UpdateOptions Options { get; set; } = UpdateOptions.Default;

    public UpdateOverview Updates { get; set; } = new(
    [
        new("app", UpdateStatus.UpToDate, "0.1.0", "0.1.0", 0, null, null),
        new("drivers", UpdateStatus.Available, "2026-12-13", "0.8.3", 5, null, "https://github.com/gahingwoo/woa-rockchip/releases/tag/0.8.3"),
        new("graphics", UpdateStatus.Available, "3.13.27.110", "3.13.28.844", 1, null, null),
        new("npu", UpdateStatus.UpToDate, "0.4.2.0", "0.4.2.0", 0, null, null),
        new("tools", UpdateStatus.Available, "0.8.0", "0.8.3", 0, null, null),
        new("charsiu", UpdateStatus.NotInstalled, null, "0.4.0", 0, null, null),
        new("firmware", UpdateStatus.Manual, "0.6.3", "0.7.0", 0, "firmware_pc", "https://github.com/gahingwoo/edk2-rk3576/releases/tag/0.7.0"),
    ], new DateTimeOffset(2026, 12, 24, 9, 30, 0, TimeSpan.Zero), null);

    public UpdateResult? InstallResult { get; set; }

    public MonitorSample Monitor { get; set; } = new(
        new List<TemperatureReading> { new("soc", "SoC", 48500), new("gpu", "GPU", 47000) },
        new CpuSample(12.5, new List<ClusterSample>
        {
            new("little", 1416000000),
            new("big", 2208000000),
        }),
        new DeviceSample(3.0, 400000000),
        new DeviceSample(null, null),
        new FanSample("balanced", null));

    public List<SettingInfo> Settings { get; set; } = new()
    {
        new("monitor_widget", "bool", "1", "1", new List<string>(), false, new List<string>()),
    };

    public List<BootEntry> BootEntries { get; set; } = new()
    {
        new("windows", "Windows Boot Manager", true),
        new("armbian", "Armbian", false),
    };

    public List<KnownProblem> Problems { get; set; } = new()
    {
        new("example", "Example problem", null),
    };

    public string LogsPath { get; set; } = @"C:\ProgramData\RockchipTools\logs\logs.zip";

    public BackendError? FailWith { get; set; }
    public List<string> Calls { get; } = new();

    private void Enter(string call)
    {
        Calls.Add(call);
        if (FailWith is not null) throw new BackendException(FailWith);
    }

    public Task<Overview> GetOverviewAsync(CancellationToken ct = default)
    { Enter("overview"); return Task.FromResult(Overview); }

    public Task<MonitorSample> GetMonitorSampleAsync(CancellationToken ct = default)
    { Enter("monitor"); return Task.FromResult(Monitor); }

    public Task<IReadOnlyList<SettingInfo>> GetSettingsAsync(CancellationToken ct = default)
    { Enter("settings list"); return Task.FromResult<IReadOnlyList<SettingInfo>>(Settings.ToList()); }

    public Task<IReadOnlyList<BootEntry>> GetBootEntriesAsync(CancellationToken ct = default)
    { Enter("boot list"); return Task.FromResult<IReadOnlyList<BootEntry>>(BootEntries.ToList()); }

    public Task<IReadOnlyList<KnownProblem>> GetKnownProblemsAsync(CancellationToken ct = default)
    { Enter("problems list"); return Task.FromResult<IReadOnlyList<KnownProblem>>(Problems.ToList()); }

    public Task SetSettingAsync(string id, string value, CancellationToken ct = default)
    {
        Enter($"settings set {id} {value}");
        int i = Settings.FindIndex(s => s.Id == id);
        if (i >= 0) Settings[i] = Settings[i] with { Value = value };
        return Task.CompletedTask;
    }

    public FixOffer Fixes { get; set; } = new(true, true, true);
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

    public Task<UpdateOptions> GetUpdateOptionsAsync(CancellationToken ct = default)
    { Enter("update options"); return Task.FromResult(Options); }

    public Task SetUpdateOptionsAsync(UpdateOptions options, CancellationToken ct = default)
    { Enter("update options set"); Options = options; return Task.CompletedTask; }

    public Task<UpdateOverview> GetUpdatesAsync(CheckMode mode, CancellationToken ct = default)
    { Enter($"updates {mode}"); return Task.FromResult(Updates); }

    public Task<UpdatePreview> PreviewUpdatesAsync(IReadOnlyList<string> ids, CancellationToken ct = default)
    {
        Enter("update preview " + string.Join(' ', ids));
        return Task.FromResult(new UpdatePreview(ids.Select(Products.PackageOf).Distinct().Select(id =>
        {
            var item = Updates.Items.First(i => i.Id == id);
            return new PreviewItem(id, item.Installed, item.Available ?? "", 80293278, id is "drivers" or "firmware", id == "app",
                id == "drivers"
                    ? [new("GPU (Mali-G52)", "3.13.27.110", "3.13.28.844"), new("Ethernet (GMAC)", "1.0.12.13", "1.0.12.23"),
                       new("Wi-Fi for Windows 11", null, "1.0.12.23")]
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
        return InstallResult ?? new UpdateResult(
            versions.Keys.Select(id => new UpdateOutcome(id, ct.IsCancellationRequested ? "cancelled" : null, false)).ToList(),
            versions.ContainsKey("drivers") && !ct.IsCancellationRequested, false);
    }

    // For --demo, so that the progress can be seen.
    public TimeSpan StepDelay { get; set; }

    public Task SetDefaultBootEntryAsync(string id, CancellationToken ct = default)
    {
        Enter($"boot set-default {id}");
        BootEntries = BootEntries.Select(e => e with { IsDefault = e.Id == id }).ToList();
        return Task.CompletedTask;
    }

    public Task<string> CollectLogsAsync(CancellationToken ct = default)
    { Enter("logs collect"); return Task.FromResult(LogsPath); }
}
