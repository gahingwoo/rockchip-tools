// SPDX-License-Identifier: GPL-2.0-only
// Data returned by the backend. Mirrors docs/interface.md: snake_case JSON,
// milli-degrees Celsius, Hz, bytes, null for unknown.
namespace RockchipTools.Core;

public sealed record BoardInfo(string Id, string Name, string Soc);
public sealed record FirmwareInfo(string? Version, string? Build);
public sealed record WindowsInfo(int Build, string? Edition);
public sealed record DriverInfo(string Id, string Name, string? Version, string? Date, string Status);
public sealed record TemperatureReading(string Id, string Name, int? Millicelsius);
public sealed record DiskInfo(string Name, long SizeBytes, long? FreeBytes, string? Bus);

public sealed record Overview(
    BoardInfo Board,
    FirmwareInfo Firmware,
    WindowsInfo Windows,
    IReadOnlyList<DriverInfo> Drivers,
    IReadOnlyList<TemperatureReading> Temperatures,
    IReadOnlyList<DiskInfo> Disks);

public sealed record ClusterSample(string Name, long? FreqHz);
public sealed record CpuSample(double? LoadPercent, IReadOnlyList<ClusterSample> Clusters);
public sealed record DeviceSample(double? LoadPercent, long? FreqHz);
public sealed record FanSample(string? Mode, int? Rpm);

public sealed record MonitorSample(
    IReadOnlyList<TemperatureReading> Temperatures,
    CpuSample Cpu,
    DeviceSample Gpu,
    DeviceSample Npu,
    FanSample Fan);

// Kind is "bool" or "enum". The sentence shown for a setting comes from the
// app's resource files, keyed by Id.
public sealed record SettingInfo(
    string Id,
    string Kind,
    string? Value,
    string Default,
    IReadOnlyList<string> Choices,
    bool RestartNeeded,
    IReadOnlyList<string> Boards)
{
    // From data/settings.json. Null: the window's own texts, by id.
    public LocalizedText? Title { get; init; }
    public LocalizedText? Description { get; init; }
}

public sealed record BootEntry(string Id, string Name, bool IsDefault);
public sealed record KnownProblem(string Id, string Title, string? Url);

public sealed record BackendError(string Code, string Message);

public sealed class BackendException(BackendError error) : Exception(error.Message)
{
    public BackendError Error { get; } = error;
}
