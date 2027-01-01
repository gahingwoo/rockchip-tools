// SPDX-License-Identifier: GPL-2.0-only
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RockchipTools.Core;

public sealed record LocalizedText(string En, string Zh)
{
    public JsonObject ToJson() => new JsonObject { ["en"] = En, ["zh"] = Zh };
}

public sealed record SettingValue(long Value, LocalizedText Label);

public sealed record SettingDefault(IReadOnlyList<string> Chips, int MinBuild, int? MaxBuild, long Value);

public sealed class SettingDef
{
    public string Id { get; init; } = "";
    public string Page { get; init; } = "";
    public string Driver { get; init; } = "";
    public string Location { get; init; } = "";
    public string Path { get; init; } = "";
    public string ValueName { get; init; } = "";
    public string Type { get; init; } = "";
    public IReadOnlyList<SettingValue> Values { get; init; } = Array.Empty<SettingValue>();
    public long Min { get; init; }
    public long Max { get; init; }
    public IReadOnlyList<string> Chips { get; init; } = Array.Empty<string>();
    public IReadOnlyList<SettingDefault> Defaults { get; init; } = Array.Empty<SettingDefault>();
    public string Restart { get; init; } = "none";
    public bool Experimental { get; init; }
    public LocalizedText Title { get; init; } = new LocalizedText("", "");
    public LocalizedText Description { get; init; } = new LocalizedText("", "");
    // What the driver writes down when it starts, and what each number means here.
    public string InForceValue { get; init; } = "";
    public IReadOnlyDictionary<long, long> InForceMap { get; init; } = new Dictionary<long, long>();
    // While the driver has this number there, it does not read the setting.
    public string NotWithValue { get; init; } = "";
    public long NotWithIs { get; init; }
}

/// <summary>The settings table. Anything malformed is refused at load.</summary>
public sealed class SettingsFile
{
    public IReadOnlyList<SettingDef> Settings { get; }

    private SettingsFile(IReadOnlyList<SettingDef> settings)
    {
        Settings = settings;
    }

    public static SettingsFile LoadEmbedded()
    {
        Assembly asm = typeof(SettingsFile).Assembly;
        using Stream? s = asm.GetManifestResourceStream("settings.json");
        if (s == null)
        {
            throw Bad("embedded settings.json is missing");
        }
        using var r = new StreamReader(s);
        return Load(r.ReadToEnd());
    }

    public static SettingsFile Load(string json)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json);
        }
        catch (JsonException e)
        {
            throw Bad("not valid JSON: " + e.Message);
        }
        using (doc)
        {
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw Bad("root is not an object");
            }
            if (Int(root, "schema", "root") != 1)
            {
                throw Bad("unsupported schema");
            }
            var list = new List<SettingDef>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonElement e in Arr(root, "settings", "root", true))
            {
                SettingDef d = ParseSetting(e);
                if (!ids.Add(d.Id))
                {
                    throw Bad("duplicate id " + d.Id);
                }
                list.Add(d);
            }
            return new SettingsFile(list);
        }
    }

    /// <summary>Letters, digits, underscore, dot and minus only.</summary>
    private static bool IsPlainName(string s)
    {
        if (s.Length == 0)
        {
            return false;
        }
        foreach (char c in s)
        {
            bool ok = (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')
                || c == '_' || c == '.' || c == '-';
            if (!ok)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>An hklm path must sit below SOFTWARE\Rockchip or SOFTWARE\RK3576, each part a plain name.</summary>
    private static bool IsAllowedHklmPath(string path)
    {
        string[] parts = path.Split('\\');
        if (parts.Length < 2 || !string.Equals(parts[0], "SOFTWARE", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        if (!parts[1].StartsWith("Rockchip", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(parts[1], "RK3576", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        foreach (string part in parts)
        {
            if (!IsPlainName(part) || part == "." || part == "..")
            {
                return false;
            }
        }
        return true;
    }

    private static SettingDef ParseSetting(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object)
        {
            throw Bad("a setting is not an object");
        }
        string id = Str(e, "id", "setting", true);
        if (id.Length == 0)
        {
            throw Bad("empty id");
        }
        if (!e.TryGetProperty("registry", out JsonElement reg) || reg.ValueKind != JsonValueKind.Object)
        {
            throw Bad(id + ": registry is missing");
        }
        string location = Str(reg, "location", id, true);
        string path = Str(reg, "path", id, false);
        string valueName = Str(reg, "value", id, true);
        string driver = Str(e, "driver", id, false);
        if (Str(reg, "type", id, true) != "dword")
        {
            throw Bad(id + ": only registry type dword is supported");
        }
        if (!IsPlainName(valueName))
        {
            throw Bad(id + ": bad registry value name");
        }
        if (driver.Length != 0 && !IsPlainName(driver))
        {
            throw Bad(id + ": bad driver name");
        }
        switch (location)
        {
            case "device_parameters":
            case "service_parameters":
                if (driver.Length == 0 || driver.Contains('\\') || driver.Contains('/'))
                {
                    throw Bad(id + ": bad driver name");
                }
                break;
            case "hklm":
                if (!IsAllowedHklmPath(path))
                {
                    throw Bad(id + ": hklm path is not below an allowed key");
                }
                break;
            default:
                throw Bad(id + ": unknown registry location " + location);
        }

        string type = Str(e, "type", id, true);
        var values = new List<SettingValue>();
        foreach (JsonElement v in Arr(e, "values", id, false))
        {
            if (v.ValueKind != JsonValueKind.Object)
            {
                throw Bad(id + ": a value is not an object");
            }
            values.Add(new SettingValue(
                Dword(v, "value", id),
                new LocalizedText(Str(v, "en", id, false), Str(v, "zh", id, false))));
        }
        long min = 0;
        long max = 0;
        switch (type)
        {
            case "bool":
                break;
            case "enum":
                if (values.Count == 0)
                {
                    throw Bad(id + ": enum without values");
                }
                break;
            case "int":
                min = Dword(e, "min", id);
                max = Dword(e, "max", id);
                if (min > max)
                {
                    throw Bad(id + ": min is above max");
                }
                break;
            default:
                throw Bad(id + ": unknown type " + type);
        }

        var defaults = new List<SettingDefault>();
        foreach (JsonElement d in Arr(e, "defaults", id, false))
        {
            if (d.ValueKind != JsonValueKind.Object)
            {
                throw Bad(id + ": a default is not an object");
            }
            int minBuild = d.TryGetProperty("min_build", out JsonElement mb) && mb.ValueKind != JsonValueKind.Null
                ? Int(d, "min_build", id) : 0;
            int? maxBuild = d.TryGetProperty("max_build", out JsonElement xb) && xb.ValueKind != JsonValueKind.Null
                ? Int(d, "max_build", id) : (int?)null;
            defaults.Add(new SettingDefault(StrList(d, "chips", id), minBuild, maxBuild, Dword(d, "value", id)));
        }

        string restart = Str(e, "restart", id, false);
        if (restart.Length == 0)
        {
            restart = "none";
        }
        if (restart != "none" && restart != "app" && restart != "device" && restart != "reboot")
        {
            throw Bad(id + ": unknown restart " + restart);
        }
        bool experimental = false;
        if (e.TryGetProperty("experimental", out JsonElement ex))
        {
            if (ex.ValueKind != JsonValueKind.True && ex.ValueKind != JsonValueKind.False)
            {
                throw Bad(id + ": experimental is not a boolean");
            }
            experimental = ex.GetBoolean();
        }

        string inForce = "";
        var map = new Dictionary<long, long>();
        if (e.TryGetProperty("in_force", out JsonElement f))
        {
            if (f.ValueKind != JsonValueKind.Object) throw Bad(id + ": in_force is not an object");
            inForce = Str(f, "value", id, true);
            if (location != "device_parameters" || !IsPlainName(inForce)) throw Bad(id + ": bad in_force");
            foreach (JsonElement p in Arr(f, "map", id, true))
            {
                if (p.ValueKind != JsonValueKind.Array || p.GetArrayLength() != 2 || !p[0].TryGetInt64(out long from) || !p[1].TryGetInt64(out long to))
                    throw Bad(id + ": bad in_force map");
                map[from] = to;
            }
        }

        string notWith = "";
        long notWithIs = 0;
        if (e.TryGetProperty("not_with", out JsonElement n))
        {
            if (n.ValueKind != JsonValueKind.Object) throw Bad(id + ": not_with is not an object");
            notWith = Str(n, "value", id, true);
            notWithIs = Dword(n, "is", id);
            if (location != "device_parameters" || !IsPlainName(notWith)) throw Bad(id + ": bad not_with");
        }

        var def = new SettingDef
        {
            Id = id,
            Page = Str(e, "page", id, false),
            Driver = driver,
            Location = location,
            Path = path,
            ValueName = valueName,
            Type = type,
            Values = values,
            Min = min,
            Max = max,
            Chips = StrList(e, "chips", id),
            Defaults = defaults,
            Restart = restart,
            Experimental = experimental,
            Title = Text(e, "title", id),
            Description = Text(e, "description", id),
            InForceValue = inForce,
            InForceMap = map,
            NotWithValue = notWith,
            NotWithIs = notWithIs,
        };
        foreach (SettingDefault d in defaults)
        {
            if (!SettingsService.IsAllowed(def, d.Value))
            {
                throw Bad(id + ": a default is not an allowed value");
            }
        }
        return def;
    }

    private static RkException Bad(string what) =>
        new RkException(ErrorCodes.Internal, "settings.json refused: " + what);

    private static string Str(JsonElement o, string name, string ctx, bool required)
    {
        if (!o.TryGetProperty(name, out JsonElement v) || v.ValueKind == JsonValueKind.Null)
        {
            if (required)
            {
                throw Bad(ctx + ": " + name + " is missing");
            }
            return "";
        }
        if (v.ValueKind != JsonValueKind.String)
        {
            throw Bad(ctx + ": " + name + " is not a string");
        }
        return v.GetString() ?? "";
    }

    private static int Int(JsonElement o, string name, string ctx)
    {
        if (!o.TryGetProperty(name, out JsonElement v) || v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out int i))
        {
            throw Bad(ctx + ": " + name + " is not an integer");
        }
        return i;
    }

    private static long Dword(JsonElement o, string name, string ctx)
    {
        if (!o.TryGetProperty(name, out JsonElement v) || v.ValueKind != JsonValueKind.Number
            || !v.TryGetInt64(out long l) || l < 0 || l > uint.MaxValue)
        {
            throw Bad(ctx + ": " + name + " is not a 32-bit unsigned integer");
        }
        return l;
    }

    private static IEnumerable<JsonElement> Arr(JsonElement o, string name, string ctx, bool required)
    {
        if (!o.TryGetProperty(name, out JsonElement v) || v.ValueKind == JsonValueKind.Null)
        {
            if (required)
            {
                throw Bad(ctx + ": " + name + " is missing");
            }
            return Array.Empty<JsonElement>();
        }
        if (v.ValueKind != JsonValueKind.Array)
        {
            throw Bad(ctx + ": " + name + " is not an array");
        }
        return v.EnumerateArray().ToList();
    }

    private static IReadOnlyList<string> StrList(JsonElement o, string name, string ctx)
    {
        var l = new List<string>();
        foreach (JsonElement v in Arr(o, name, ctx, false))
        {
            if (v.ValueKind != JsonValueKind.String)
            {
                throw Bad(ctx + ": " + name + " holds a non-string");
            }
            l.Add(v.GetString() ?? "");
        }
        return l;
    }

    private static LocalizedText Text(JsonElement o, string name, string ctx)
    {
        if (!o.TryGetProperty(name, out JsonElement v) || v.ValueKind == JsonValueKind.Null)
        {
            return new LocalizedText("", "");
        }
        if (v.ValueKind != JsonValueKind.Object)
        {
            throw Bad(ctx + ": " + name + " is not an object");
        }
        return new LocalizedText(Str(v, "en", ctx, false), Str(v, "zh", ctx, false));
    }
}
