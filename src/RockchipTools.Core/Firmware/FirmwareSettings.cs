// SPDX-License-Identifier: GPL-2.0-only
using System.Buffers.Binary;
using System.Text.Json;

namespace RockchipTools.Core.Firmware;

/// <summary>One option of FEATURES.json "settings.options" (settings.schema 1),
/// as scripts/features.py of the firmware writes it.</summary>
public sealed record FirmwareOption(
    string Id, string VariableName, Guid VariableGuid, uint Attributes, int VariableSize,
    int Offset, int Width, string Type, long? Default, long? Min, long? Max,
    IReadOnlyList<long> Values, bool ResetRequired,
    IReadOnlyList<string> HiddenWhen, IReadOnlyList<string> GrayedOutWhen)
{
    public const uint NonVolatile = 1, BootService = 2, Runtime = 4;

    /// <summary>Windows can only see a variable with RUNTIME_ACCESS.</summary>
    public bool ReachableFromWindows => (Attributes & Runtime) != 0;
}

/// <summary>Reads and writes firmware variables. The Windows one calls
/// Get/SetFirmwareEnvironmentVariableEx; tests use recorded variables.</summary>
public interface IFirmwareVariables
{
    /// <summary>The variable's bytes and attributes, or null when it does not exist.</summary>
    (byte[] Data, uint Attributes)? Read(string name, Guid guid);
    void Write(string name, Guid guid, byte[] data, uint attributes);
}

public sealed class FirmwareSettingException(string code, string message) : Exception(message)
{
    /// <summary>snake_case, as the error code of docs/interface.md.</summary>
    public string Code { get; } = code;
}

public static class FirmwareSettings
{
    /// <summary>The options of one board from FEATURES.json (key "boards"),
    /// or from a board's features.json (boardKey null).</summary>
    public static IReadOnlyList<FirmwareOption> Parse(string json, string? boardKey)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (boardKey != null)
        {
            if (!root.TryGetProperty("boards", out var boards) || !boards.TryGetProperty(boardKey, out root))
                throw new FirmwareSettingException("unknown_board", $"no board {boardKey} in the settings description");
        }
        var settings = root.GetProperty("settings");
        if (settings.GetProperty("schema").GetInt32() != 1)
            throw new FirmwareSettingException("unknown_schema", "settings.schema is not 1");
        var list = new List<FirmwareOption>();
        foreach (var o in settings.GetProperty("options").EnumerateArray())
        {
            var v = o.GetProperty("variable");
            list.Add(new FirmwareOption(
                o.GetProperty("id").GetString()!,
                v.GetProperty("name").GetString()!,
                Guid.Parse(v.GetProperty("guid").GetString()!),
                v.GetProperty("attributes").GetUInt32(),
                v.GetProperty("size").GetInt32(),
                o.GetProperty("offset").GetInt32(),
                o.GetProperty("width").GetInt32(),
                o.GetProperty("type").GetString()!,
                Number(o, "default"), Number(o, "min"), Number(o, "max"),
                o.TryGetProperty("values", out var vals)
                    ? vals.EnumerateArray().Select(x => x.GetProperty("value").GetInt64()).ToList()
                    : [],
                o.TryGetProperty("resetRequired", out var r) && r.GetBoolean(),
                Strings(o, "hiddenWhen"), Strings(o, "grayedOutWhen")));
        }
        return list;
    }

    private static long? Number(JsonElement o, string name) =>
        o.TryGetProperty(name, out var e) && e.ValueKind == JsonValueKind.Number ? e.GetInt64() : null;

    private static IReadOnlyList<string> Strings(JsonElement o, string name) =>
        o.TryGetProperty(name, out var e) && e.ValueKind == JsonValueKind.Array
            ? e.EnumerateArray().Select(x => x.GetString()!).ToList() : [];

    private static bool IsInteger(FirmwareOption o) =>
        o.Type is "oneof" or "checkbox" or "numeric" && o.Width is 1 or 2 or 4 or 8;

    /// <summary>The current value, or null when the variable does not exist
    /// (the firmware then uses the default).</summary>
    public static long? Get(IFirmwareVariables vars, FirmwareOption o)
    {
        if (!IsInteger(o))
            throw new FirmwareSettingException("unsupported_type", $"{o.Id}: type {o.Type} is not handled");
        var v = vars.Read(o.VariableName, o.VariableGuid);
        if (v == null) return null;
        Check(o, v.Value.Data);
        return ReadLe(v.Value.Data.AsSpan(o.Offset, o.Width));
    }

    /// <summary>Changes one option and leaves the other bytes of its variable alone.
    /// Refuses whatever the description does not allow.</summary>
    public static void Set(IFirmwareVariables vars, FirmwareOption o, long value)
    {
        if (!IsInteger(o))
            throw new FirmwareSettingException("unsupported_type", $"{o.Id}: type {o.Type} is not handled");
        if (!o.ReachableFromWindows)
            throw new FirmwareSettingException("not_reachable", $"{o.Id}: the variable has no runtime access");
        if (o.Values.Count > 0 ? !o.Values.Contains(value) : value < (o.Min ?? 0) || value > (o.Max ?? long.MaxValue))
            throw new FirmwareSettingException("value_not_allowed", $"{o.Id}: {value} is not an allowed value");
        var v = vars.Read(o.VariableName, o.VariableGuid);
        // A variable the firmware has not created: do not make it, the size
        // and the other fields are the firmware's to set.
        if (v == null)
            throw new FirmwareSettingException("variable_missing", $"{o.Id}: the firmware has not created {o.VariableName}");
        Check(o, v.Value.Data);
        if (v.Value.Attributes != o.Attributes)
            throw new FirmwareSettingException("description_mismatch", $"{o.Id}: attributes differ from the description");
        var data = (byte[])v.Value.Data.Clone();
        var span = data.AsSpan(o.Offset, o.Width);
        for (var i = 0; i < o.Width; i++) span[i] = (byte)(value >> (8 * i));
        if (data.AsSpan().SequenceEqual(v.Value.Data)) return;   // no write, no flash wear
        vars.Write(o.VariableName, o.VariableGuid, data, o.Attributes);
    }

    private static void Check(FirmwareOption o, byte[] data)
    {
        // The description belongs to another firmware build than the one running.
        if (data.Length != o.VariableSize || o.Offset + o.Width > data.Length)
            throw new FirmwareSettingException("description_mismatch",
                $"{o.Id}: {o.VariableName} is {data.Length} bytes, the description says {o.VariableSize}");
    }

    private static long ReadLe(ReadOnlySpan<byte> s) => s.Length switch
    {
        1 => s[0],
        2 => BinaryPrimitives.ReadUInt16LittleEndian(s),
        4 => BinaryPrimitives.ReadUInt32LittleEndian(s),
        _ => BinaryPrimitives.ReadInt64LittleEndian(s),
    };
}
