// SPDX-License-Identifier: GPL-2.0-only
using System;
using System.Collections.Generic;

namespace RockchipTools.Core.Sensors;

/// <summary>
/// A scripted sensor for tests and for running the UI without a board.
/// Each Read() takes the next step; the last step repeats. A null step throws.
/// </summary>
public sealed class FakeSensorSource : ISensorSource
{
    private readonly double?[] _script;
    private int _next;

    public FakeSensorSource(
        string id,
        string kind,
        string unit,
        SensorLabel label,
        params double?[] script)
    {
        Id = id;
        Kind = kind;
        Unit = unit;
        Label = label;
        _script = script is null || script.Length == 0 ? new double?[] { 0.0 } : script;
    }

    public string Id { get; }

    public string Kind { get; }

    public string Unit { get; }

    public SensorLabel Label { get; }

    public int ReadCount { get; private set; }

    /// <summary>A temperature sensor in degrees Celsius.</summary>
    public static FakeSensorSource Temperature(string id, params double?[] script)
    {
        return new FakeSensorSource(
            id, SensorKind.Temperature, SensorUnit.Celsius, new SensorLabel("CPU temperature", "CPU 温度"), script);
    }

    /// <summary>A sensor whose every read throws.</summary>
    public static FakeSensorSource Throwing(string id)
    {
        return new FakeSensorSource(
            id, SensorKind.FanRpm, SensorUnit.Rpm, new SensorLabel("Fan speed", "风扇转速"), new double?[] { null });
    }

    public SensorReading Read()
    {
        ReadCount++;
        double? step = _script[Math.Min(_next, _script.Length - 1)];
        if (_next < _script.Length - 1)
        {
            _next++;
        }

        if (step is null)
        {
            throw new InvalidOperationException("scripted sensor failure: " + Id);
        }

        return SensorReading.Ok(this, step.Value);
    }
}
