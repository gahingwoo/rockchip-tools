// SPDX-License-Identifier: GPL-2.0-only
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
        new List<DiskInfo> { new("eMMC", 62537072640, 30000000000, "emmc") },
        new List<UpdateInfo>
        {
            new("drivers", "drivers", "0.8.0", "0.8.1"),
            new("maliwddm", "graphics", "1.0.0.0", null),
            new("firmware", "firmware", "0.7.0", null),
        });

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

    public Task InstallUpdateAsync(string id, CancellationToken ct = default)
    { Enter($"update install {id}"); return Task.CompletedTask; }

    public Task SetDefaultBootEntryAsync(string id, CancellationToken ct = default)
    {
        Enter($"boot set-default {id}");
        BootEntries = BootEntries.Select(e => e with { IsDefault = e.Id == id }).ToList();
        return Task.CompletedTask;
    }

    public Task<string> CollectLogsAsync(CancellationToken ct = default)
    { Enter("logs collect"); return Task.FromResult(LogsPath); }
}
