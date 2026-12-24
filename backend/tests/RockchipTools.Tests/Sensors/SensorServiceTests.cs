// SPDX-License-Identifier: GPL-2.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using RockchipTools.Core.Sensors;
using Xunit;

namespace RockchipTools.Tests.Sensors;

public class SensorServiceTests
{
    private static readonly DateTimeOffset FixedTime = new(2026, 12, 24, 17, 30, 0, TimeSpan.FromHours(13));

    private static SensorService Service(
        IEnumerable<ISensorSource> sources,
        Func<int, CancellationToken, Task>? delay = null)
    {
        return new SensorService(sources, () => FixedTime, delay ?? ((_, _) => Task.CompletedTask));
    }

    [Fact]
    public void Once_ExactJson()
    {
        var service = Service(new[] { FakeSensorSource.Temperature("cpu.temp", 47.5) });

        string line = SensorJson.SerializeOnce(service.ReadOnce());

        Assert.Equal(
            "{\"schema\":1,\"ok\":true,\"data\":{\"time\":\"2026-12-24T04:30:00.000Z\",\"sensors\":["
            + "{\"id\":\"cpu.temp\",\"kind\":\"temperature\",\"unit\":\"C\",\"value\":47.5,\"status\":\"ok\","
            + "\"label\":{\"en\":\"CPU temperature\",\"zh\":\"CPU 温度\"}}]}}",
            line);
        Assert.DoesNotContain("\n", line);
    }

    [Fact]
    public void Once_FieldNames()
    {
        var service = Service(new[] { FakeSensorSource.Temperature("cpu.temp", 47.5) });

        using JsonDocument doc = JsonDocument.Parse(SensorJson.SerializeOnce(service.ReadOnce()));
        JsonElement root = doc.RootElement;

        Assert.Equal(new[] { "schema", "ok", "data" }, root.EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Equal(1, root.GetProperty("schema").GetInt32());
        Assert.True(root.GetProperty("ok").GetBoolean());
        JsonElement data = root.GetProperty("data");
        Assert.Equal(new[] { "time", "sensors" }, data.EnumerateObject().Select(p => p.Name).ToArray());
        JsonElement sensor = data.GetProperty("sensors")[0];
        Assert.Equal(
            new[] { "id", "kind", "unit", "value", "status", "label" },
            sensor.EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Equal(
            new[] { "en", "zh" },
            sensor.GetProperty("label").EnumerateObject().Select(p => p.Name).ToArray());
    }

    [Fact]
    public void Time_IsIsoUtc()
    {
        var service = Service(Array.Empty<ISensorSource>());

        SensorSnapshot snapshot = service.ReadOnce();
        using JsonDocument doc = JsonDocument.Parse(SensorJson.SerializeOnce(snapshot));
        string? time = doc.RootElement.GetProperty("data").GetProperty("time").GetString();

        Assert.Equal(TimeSpan.Zero, snapshot.Time.Offset);
        Assert.Equal("2026-12-24T04:30:00.000Z", time);
        Assert.Equal(FixedTime, DateTimeOffset.Parse(time!, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void ThrowingSource_IsUnavailable_OthersStillRead()
    {
        var service = Service(new ISensorSource[]
        {
            FakeSensorSource.Throwing("fan.rpm"),
            FakeSensorSource.Temperature("cpu.temp", 50),
        });

        SensorSnapshot snapshot = service.ReadOnce();

        Assert.Equal(2, snapshot.Sensors.Count);
        Assert.Equal("fan.rpm", snapshot.Sensors[0].Id);
        Assert.Equal(SensorStatus.Unavailable, snapshot.Sensors[0].Status);
        Assert.Null(snapshot.Sensors[0].Value);
        Assert.Equal(SensorStatus.Ok, snapshot.Sensors[1].Status);
        Assert.Equal(50.0, snapshot.Sensors[1].Value);

        string line = SensorJson.SerializeOnce(snapshot);
        Assert.Contains("\"id\":\"fan.rpm\",\"kind\":\"fan_rpm\",\"unit\":\"rpm\",\"value\":null,\"status\":\"unavailable\"", line);
    }

    [Fact]
    public void NaN_IsUnavailable()
    {
        var service = Service(new[] { FakeSensorSource.Temperature("cpu.temp", double.NaN) });

        SensorReading reading = service.ReadOnce().Sensors[0];

        Assert.Equal(SensorStatus.Unavailable, reading.Status);
        Assert.Null(reading.Value);
    }

    [Theory]
    [InlineData(0, 250)]
    [InlineData(-5, 250)]
    [InlineData(249, 250)]
    [InlineData(250, 250)]
    [InlineData(1000, 1000)]
    [InlineData(60000, 60000)]
    [InlineData(60001, 60000)]
    [InlineData(int.MaxValue, 60000)]
    public void Interval_IsClamped(int asked, int expected)
    {
        Assert.Equal(expected, SensorService.ClampInterval(asked));
    }

    [Fact]
    public async Task Watch_UsesClampedInterval()
    {
        using var cts = new CancellationTokenSource();
        var delays = new List<int>();
        var service = Service(
            new[] { FakeSensorSource.Temperature("cpu.temp", 40) },
            (ms, _) =>
            {
                delays.Add(ms);
                cts.Cancel();
                return Task.CompletedTask;
            });

        await foreach (SensorSnapshot ignored in service.Watch(1, cts.Token))
        {
        }

        Assert.Equal(new[] { 250 }, delays);
    }

    [Fact]
    public async Task Watch_YieldsSamplesThenStopsOnCancel()
    {
        using var cts = new CancellationTokenSource();
        int delayCalls = 0;
        var source = FakeSensorSource.Temperature("cpu.temp", 40, 41, 42);
        var service = Service(
            new[] { source },
            (_, ct) =>
            {
                delayCalls++;
                if (delayCalls == 3)
                {
                    cts.Cancel();
                }

                ct.ThrowIfCancellationRequested();
                return Task.CompletedTask;
            });

        var values = new List<double?>();
        await foreach (SensorSnapshot snapshot in service.Watch(500, cts.Token))
        {
            values.Add(snapshot.Sensors[0].Value);
        }

        Assert.Equal(new double?[] { 40, 41, 42 }, values);
        Assert.Equal(3, source.ReadCount);
    }

    [Fact]
    public async Task WatchLines_StartSamplesEnd_ThrowDoesNotKillStream()
    {
        using var cts = new CancellationTokenSource();
        int delayCalls = 0;
        var service = Service(
            new ISensorSource[]
            {
                FakeSensorSource.Temperature("cpu.temp", 40, null, 42),
                FakeSensorSource.Throwing("fan.rpm"),
            },
            (_, _) =>
            {
                delayCalls++;
                if (delayCalls == 3)
                {
                    cts.Cancel();
                }

                return Task.CompletedTask;
            });

        var lines = new List<string>();
        await foreach (string line in service.WatchLines(100, cts.Token))
        {
            lines.Add(line);
        }

        Assert.Equal(5, lines.Count);
        Assert.Equal(
            "{\"schema\":1,\"event\":\"start\",\"ok\":true,\"data\":{\"interval_ms\":250,\"sensors\":[\"cpu.temp\",\"fan.rpm\"]}}",
            lines[0]);
        Assert.Equal("{\"schema\":1,\"event\":\"end\",\"ok\":true}", lines[4]);

        var cpu = new List<string>();
        for (int i = 1; i <= 3; i++)
        {
            using JsonDocument doc = JsonDocument.Parse(lines[i]);
            JsonElement root = doc.RootElement;
            Assert.Equal(1, root.GetProperty("schema").GetInt32());
            Assert.Equal("sample", root.GetProperty("event").GetString());
            Assert.True(root.GetProperty("ok").GetBoolean());
            JsonElement sensors = root.GetProperty("data").GetProperty("sensors");
            Assert.Equal(2, sensors.GetArrayLength());
            cpu.Add(sensors[0].GetProperty("status").GetString() + ":" + sensors[0].GetProperty("value").GetRawText());
            Assert.Equal("unavailable", sensors[1].GetProperty("status").GetString());
            Assert.Equal(JsonValueKind.Null, sensors[1].GetProperty("value").ValueKind);
        }

        Assert.Equal(new[] { "ok:40", "unavailable:null", "ok:42" }, cpu);
    }

    [Fact]
    public async Task Watch_AlreadyCancelled_YieldsNothing()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var service = Service(new[] { FakeSensorSource.Temperature("cpu.temp", 40) });

        int count = 0;
        await foreach (SensorSnapshot ignored in service.Watch(1000, cts.Token))
        {
            count++;
        }

        Assert.Equal(0, count);
    }

    [Fact]
    public void Numbers_UseDecimalPoint_UnderGermanCulture()
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        CultureInfo beforeUi = CultureInfo.CurrentUICulture;
        try
        {
            var german = new CultureInfo("de-DE");
            CultureInfo.CurrentCulture = german;
            CultureInfo.CurrentUICulture = german;
            var service = Service(new[] { FakeSensorSource.Temperature("cpu.temp", 47.5) });

            string line = SensorJson.SerializeOnce(service.ReadOnce());

            Assert.Contains("\"value\":47.5,", line);
            Assert.DoesNotContain("47,5", line);
            Assert.Contains("\"time\":\"2026-12-24T04:30:00.000Z\"", line);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
            CultureInfo.CurrentUICulture = beforeUi;
        }
    }
}
