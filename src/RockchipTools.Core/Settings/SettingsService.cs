// SPDX-License-Identifier: GPL-2.0-only
using System.Globalization;
using System.Security;
using System.Text.Json.Nodes;

namespace RockchipTools.Core;

public sealed class SettingsService
{
    private readonly SettingsFile _file;
    private readonly IRegistry _reg;
    private readonly IDeviceLocator _devices;
    private readonly ISystemInfo _info;

    public SettingsService(SettingsFile file, IRegistry reg, IDeviceLocator devices, ISystemInfo info)
    {
        _file = file;
        _reg = reg;
        _devices = devices;
        _info = info;
    }

    public IEnumerable<string> DriverNames =>
        _file.Settings.Select(s => s.Driver).Where(d => d.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>The number the driver wrote at its last start, as a value of the setting; null when it says nothing.</summary>
    public long? InForce(SettingDef d)
    {
        try
        {
            if (d.InForceValue.Length == 0 || ResolveKey(d) is not string key) return null;
            return _reg.ReadDword(key + "\\" + d.Driver, d.InForceValue) is uint v && d.InForceMap.TryGetValue(v, out long is_) ? is_ : null;
        }
        catch (Exception e) when (e is UnauthorizedAccessException || e is SecurityException || e is IOException)
        {
            return null;
        }
    }

    /// <summary>Does the driver run in a way in which it does not read the setting?</summary>
    public bool IsIgnored(SettingDef d)
    {
        try
        {
            return d.NotWithValue.Length > 0 && ResolveKey(d) is string key && _reg.ReadDword(key + "\\" + d.Driver, d.NotWithValue) == d.NotWithIs;
        }
        catch (Exception e) when (e is UnauthorizedAccessException || e is SecurityException || e is IOException)
        {
            return false;
        }
    }

    /// <summary>What is stored; null when the driver decides by itself.</summary>
    public long? Stored(SettingDef d) => ResolveKey(d) is string key ? _reg.ReadDword(key, d.ValueName) : null;

    /// <summary>Is there a device with this driver?</summary>
    public bool HasDevice(SettingDef d) => d.Location != "device_parameters" || ResolveKey(d) != null;

    public IReadOnlyList<SettingDef> All => _file.Settings;

    public bool IsSupported(SettingDef d) => IsSupported(d, _info.Chip, _info.WindowsBuild);

    public JsonObject List()
    {
        string chip = _info.Chip;
        int build = _info.WindowsBuild;
        var arr = new JsonArray();
        foreach (SettingDef d in _file.Settings)
        {
            arr.Add(Describe(d, chip, build));
        }
        return new JsonObject { ["settings"] = arr };
    }

    public JsonObject Get(string id)
    {
        return Describe(Find(id), _info.Chip, _info.WindowsBuild);
    }

    public JsonObject Set(string id, string valueText)
    {
        SettingDef d = Find(id);
        EnsureSupported(d);
        long value = ParseValue(d, valueText);
        string key = ResolveKey(d) ?? throw NoDevice(d);
        Guarded(d, () => _reg.WriteDword(key, d.ValueName, (uint)value));
        return new JsonObject { ["id"] = d.Id, ["value"] = value, ["restart"] = d.Restart };
    }

    /// <summary>Deletes the registry value, so the driver default applies again.</summary>
    public JsonObject Reset(string id)
    {
        SettingDef d = Find(id);
        EnsureSupported(d);
        string key = ResolveKey(d) ?? throw NoDevice(d);
        Guarded(d, () => _reg.DeleteValue(key, d.ValueName));
        return new JsonObject
        {
            ["id"] = d.Id,
            ["value"] = Num(DefaultFor(d, _info.Chip, _info.WindowsBuild)),
            ["restart"] = d.Restart,
        };
    }

    public static bool IsAllowed(SettingDef d, long value)
    {
        switch (d.Type)
        {
            case "bool":
                return value == 0 || value == 1;
            case "enum":
                return d.Values.Any(v => v.Value == value);
            case "int":
                return value >= d.Min && value <= d.Max;
            default:
                return false;
        }
    }

    public static long? DefaultFor(SettingDef d, string chip, int build)
    {
        foreach (SettingDefault x in d.Defaults)
        {
            if (x.Chips.Count > 0 && !x.Chips.Contains(chip))
            {
                continue;
            }
            if (build < x.MinBuild || (x.MaxBuild.HasValue && build > x.MaxBuild.Value))
            {
                continue;
            }
            return x.Value;
        }
        return null;
    }

    /// <summary>
    /// Supported means: the chip is listed (an empty list means every chip) and,
    /// when the setting has defaults, one of them covers this chip and Windows build.
    /// </summary>
    public static bool IsSupported(SettingDef d, string chip, int build)
    {
        if (d.Chips.Count > 0 && !d.Chips.Contains(chip))
        {
            return false;
        }
        return d.Defaults.Count == 0 || DefaultFor(d, chip, build).HasValue;
    }

    private JsonObject Describe(SettingDef d, string chip, int build)
    {
        long? def = DefaultFor(d, chip, build);
        long? stored = null;
        try
        {
            string? key = ResolveKey(d);
            if (key != null)
            {
                uint? v = _reg.ReadDword(key, d.ValueName);
                if (v.HasValue)
                {
                    stored = v.Value;
                }
            }
        }
        catch (Exception e) when (e is UnauthorizedAccessException || e is SecurityException || e is IOException)
        {
            stored = null;
        }

        var values = new JsonArray();
        foreach (SettingValue v in d.Values)
        {
            values.Add(new JsonObject { ["value"] = v.Value, ["en"] = v.Label.En, ["zh"] = v.Label.Zh });
        }
        var o = new JsonObject
        {
            ["id"] = d.Id,
            ["page"] = d.Page,
            ["type"] = d.Type,
            ["values"] = values,
            ["restart"] = d.Restart,
            ["experimental"] = d.Experimental,
            ["title"] = d.Title.ToJson(),
            ["description"] = d.Description.ToJson(),
            ["supported"] = IsSupported(d, chip, build),
            ["current"] = Num(stored ?? def),
            ["default"] = Num(def),
            ["is_default"] = !stored.HasValue || stored == def,
            ["in_force"] = Num(InForce(d)),
        };
        if (d.Type == "int")
        {
            o["min"] = d.Min;
            o["max"] = d.Max;
        }
        return o;
    }

    private SettingDef Find(string id)
    {
        foreach (SettingDef d in _file.Settings)
        {
            if (string.Equals(d.Id, id, StringComparison.Ordinal))
            {
                return d;
            }
        }
        throw new RkException(ErrorCodes.UnknownSetting, "Unknown setting id.");
    }

    private void EnsureSupported(SettingDef d)
    {
        if (!IsSupported(d, _info.Chip, _info.WindowsBuild))
        {
            throw new RkException(ErrorCodes.NotSupported,
                "Setting " + d.Id + " is not supported on this chip or Windows build.");
        }
    }

    private static long ParseValue(SettingDef d, string text)
    {
        long value;
        if (d.Type == "bool" && (text == "true" || text == "on"))
        {
            value = 1;
        }
        else if (d.Type == "bool" && (text == "false" || text == "off"))
        {
            value = 0;
        }
        else if (!long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value))
        {
            throw new RkException(ErrorCodes.BadValue, "Value is not a number.");
        }
        if (!IsAllowed(d, value))
        {
            throw new RkException(ErrorCodes.BadValue, "Value is not allowed for setting " + d.Id + ".");
        }
        return value;
    }

    /// <summary>Registry key below HKLM, or null when the device is not present.</summary>
    private string? ResolveKey(SettingDef d)
    {
        switch (d.Location)
        {
            case "device_parameters":
                string? inst = _devices.FindDeviceInstance(d.Driver);
                return inst == null ? null : RegistryPaths.Enum + "\\" + inst + "\\Device Parameters";
            case "service_parameters":
                // Never create the key of a driver that is not installed.
                if (!_info.GetDriver(d.Driver).Present)
                {
                    return null;
                }
                return RegistryPaths.Services + "\\" + d.Driver + "\\Parameters";
            default:
                string p = d.Path;
                if (p.StartsWith("HKLM\\", StringComparison.OrdinalIgnoreCase))
                {
                    p = p.Substring(5);
                }
                return p;
        }
    }

    private static RkException NoDevice(SettingDef d) =>
        new RkException(ErrorCodes.DeviceNotFound, "No device is bound to driver " + d.Driver + ".");

    private static void Guarded(SettingDef d, Action action)
    {
        try
        {
            action();
        }
        catch (IOException e)
        {
            throw new RkException(ErrorCodes.Io, "Registry error: " + e.Message);
        }
        catch (Exception e) when (e is UnauthorizedAccessException || e is SecurityException)
        {
            throw new RkException(ErrorCodes.AccessDenied, "Access denied while changing setting " + d.Id + ".");
        }
    }

    private static JsonNode? Num(long? v) => v.HasValue ? JsonValue.Create(v.Value) : null;
}
