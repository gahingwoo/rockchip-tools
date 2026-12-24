// SPDX-License-Identifier: GPL-2.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace RockchipTools.Core.Sensors;

/// <summary>
/// The JSON lines of `rktools sensors` (contract version 1). Written by hand
/// with Utf8JsonWriter so that field names and order do not depend on
/// serializer options set elsewhere. One line, no trailing newline.
/// </summary>
public static class SensorJson
{
    public const int ApiVersion = 1;

    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Indented = false,
        // Chinese labels stay readable in the line instead of \uXXXX.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string FormatTime(DateTimeOffset time)
    {
        return time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
    }

    /// <summary>{"schema":1,"ok":true,"data":{"time":...,"sensors":[...]}}</summary>
    public static string SerializeOnce(SensorSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return Write(null, w => WriteSnapshot(w, snapshot));
    }

    /// <summary>{"schema":1,"event":"sample","ok":true,"data":{...}}</summary>
    public static string SerializeEvent(SensorSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return Write("sample", w => WriteSnapshot(w, snapshot));
    }

    /// <summary>{"schema":1,"event":"start","ok":true,"data":{"interval_ms":1000,"sensors":["cpu.temp"]}}</summary>
    public static string SerializeStart(IEnumerable<string> sensorIds, int intervalMs)
    {
        ArgumentNullException.ThrowIfNull(sensorIds);
        return Write("start", w =>
        {
            w.WriteStartObject("data");
            w.WriteNumber("interval_ms", intervalMs);
            w.WriteStartArray("sensors");
            foreach (string id in sensorIds)
            {
                w.WriteStringValue(id);
            }

            w.WriteEndArray();
            w.WriteEndObject();
        });
    }

    /// <summary>{"schema":1,"event":"end","ok":true}</summary>
    public static string SerializeEnd()
    {
        return Write("end", null);
    }

    private static string Write(string? eventName, Action<Utf8JsonWriter>? writeData)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, WriterOptions))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schema", ApiVersion);
            if (eventName is not null)
            {
                writer.WriteString("event", eventName);
            }

            writer.WriteBoolean("ok", true);
            writeData?.Invoke(writer);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteSnapshot(Utf8JsonWriter w, SensorSnapshot snapshot)
    {
        w.WriteStartObject("data");
        w.WriteString("time", FormatTime(snapshot.Time));
        w.WriteStartArray("sensors");
        foreach (SensorReading r in snapshot.Sensors)
        {
            w.WriteStartObject();
            w.WriteString("id", r.Id);
            w.WriteString("kind", r.Kind);
            w.WriteString("unit", r.Unit);
            if (r.Value is double v && double.IsFinite(v) && r.Status == SensorStatus.Ok)
            {
                w.WriteNumber("value", v);
            }
            else
            {
                w.WriteNull("value");
            }

            w.WriteString("status", r.Status == SensorStatus.Ok && r.Value is double f && double.IsFinite(f)
                ? SensorStatus.Ok
                : SensorStatus.Unavailable);
            w.WriteStartObject("label");
            w.WriteString("en", r.Label.En);
            w.WriteString("zh", r.Label.Zh);
            w.WriteEndObject();
            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteEndObject();
    }
}
