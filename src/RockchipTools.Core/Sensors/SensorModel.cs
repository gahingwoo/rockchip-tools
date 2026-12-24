// SPDX-License-Identifier: GPL-2.0-only
using System;
using System.Collections.Generic;

namespace RockchipTools.Core.Sensors;

/// <summary>Values of the "kind" field (contract version 1).</summary>
public static class SensorKind
{
    public const string Temperature = "temperature";
    public const string FanRpm = "fan_rpm";
    public const string FanPercent = "fan_percent";
    public const string Frequency = "frequency";
    public const string Load = "load";
    public const string Power = "power";
    public const string Voltage = "voltage";
}

/// <summary>Values of the "unit" field (contract version 1).</summary>
public static class SensorUnit
{
    public const string Celsius = "C";
    public const string Rpm = "rpm";
    public const string Percent = "%";
    public const string Megahertz = "MHz";
    public const string Watt = "W";
    public const string Volt = "V";
}

/// <summary>Values of the "status" field (contract version 1).</summary>
public static class SensorStatus
{
    public const string Ok = "ok";
    public const string Unavailable = "unavailable";
}

public sealed record SensorLabel(string En, string Zh);

public sealed record SensorReading(
    string Id,
    string Kind,
    string Unit,
    double? Value,
    string Status,
    SensorLabel Label)
{
    public static SensorReading Ok(ISensorSource source, double value)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new SensorReading(source.Id, source.Kind, source.Unit, value, SensorStatus.Ok, source.Label);
    }

    public static SensorReading Unavailable(ISensorSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new SensorReading(source.Id, source.Kind, source.Unit, null, SensorStatus.Unavailable, source.Label);
    }
}

public sealed record SensorSnapshot(DateTimeOffset Time, IReadOnlyList<SensorReading> Sensors);

/// <summary>
/// One sensor. Read() may throw: SensorService turns that into an
/// "unavailable" reading built from Id, Kind, Unit and Label.
/// </summary>
public interface ISensorSource
{
    string Id { get; }

    string Kind { get; }

    string Unit { get; }

    SensorLabel Label { get; }

    SensorReading Read();
}
