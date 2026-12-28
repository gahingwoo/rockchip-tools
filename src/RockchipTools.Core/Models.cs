// SPDX-License-Identifier: GPL-2.0-only
// Data returned by the backend. Mirrors docs/interface.md: snake_case JSON,
// milli-degrees Celsius, Hz, bytes, null for unknown.
namespace RockchipTools.Core;

public sealed record BoardInfo(string Id, string Name, string Soc);
public sealed record FirmwareInfo(string? Version, string? Build);
public sealed record WindowsInfo(int Build, string? Edition);
public sealed record DriverInfo(string Id, string Name, string? Version, string? Date, string Status);
public sealed record TemperatureReading(string Id, string Name, int? Millicelsius)
{
    // What the sensor sits on (ZoneNames); the window has a text for it.
    public string? Place { get; init; }
}

public sealed record DiskInfo(string Name, long SizeBytes, long? FreeBytes, string? Bus);

public sealed record SystemSummary(BoardInfo Board, FirmwareInfo Firmware, WindowsInfo Windows);

public sealed record Overview(
    BoardInfo Board,
    FirmwareInfo Firmware,
    WindowsInfo Windows,
    IReadOnlyList<DriverInfo> Drivers,
    IReadOnlyList<TemperatureReading> Temperatures,
    IReadOnlyList<DiskInfo> Disks);

public sealed record BackendError(string Code, string Message);

public sealed class BackendException(BackendError error) : Exception(error.Message)
{
    public BackendError Error { get; } = error;
}
