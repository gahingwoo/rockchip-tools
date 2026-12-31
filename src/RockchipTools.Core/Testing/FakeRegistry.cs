// SPDX-License-Identifier: GPL-2.0-only
namespace RockchipTools.Core.Testing;

/// <summary>In-memory registry for tests. Can simulate access denied.</summary>
public sealed class FakeRegistry : IRegistry
{
    private readonly Dictionary<string, Dictionary<string, object>> _keys =
        new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);

    public bool DenyWrite { get; set; }
    public bool DenyRead { get; set; }
    // This value alone cannot be written.
    public string? DenyValue { get; set; }

    public void AddKey(string key)
    {
        Key(key);
    }

    // The key and all below it.
    public void RemoveKeys(string key)
    {
        foreach (string k in _keys.Keys.Where(k => k.Equals(key, StringComparison.OrdinalIgnoreCase) ||
            k.StartsWith(key + "\\", StringComparison.OrdinalIgnoreCase)).ToList()) _keys.Remove(k);
    }

    public void SetString(string key, string name, string value)
    {
        Key(key)[name] = value;
    }

    public void SetDword(string key, string name, uint value)
    {
        Key(key)[name] = value;
    }

    public bool HasValue(string key, string name)
    {
        return _keys.TryGetValue(key, out var k) && k.ContainsKey(name);
    }

    public uint? ReadDword(string key, string name)
    {
        CheckRead();
        return _keys.TryGetValue(key, out var k) && k.TryGetValue(name, out object? v) && v is uint u ? u : (uint?)null;
    }

    public string? ReadString(string key, string name)
    {
        CheckRead();
        return _keys.TryGetValue(key, out var k) && k.TryGetValue(name, out object? v) ? v as string : null;
    }

    public byte[]? ReadBinary(string key, string name)
    {
        CheckRead();
        return _keys.TryGetValue(key, out var k) && k.TryGetValue(name, out object? v) ? v as byte[] : null;
    }

    public void SetBinary(string key, string name, byte[] value) => Key(key)[name] = value;

    public void WriteDword(string key, string name, uint value)
    {
        CheckWrite(name);
        Key(key)[name] = value;
    }

    public void DeleteValue(string key, string name)
    {
        CheckWrite(name);
        if (_keys.TryGetValue(key, out var k))
        {
            k.Remove(name);
        }
    }

    public IReadOnlyList<string> ValueNames(string key)
    {
        CheckRead();
        return _keys.TryGetValue(key, out var k) ? k.Keys.ToList() : new List<string>();
    }

    public IReadOnlyList<string> SubKeyNames(string key)
    {
        CheckRead();
        string prefix = key.Length == 0 ? "" : key + "\\";
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string k in _keys.Keys)
        {
            if (k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                string rest = k.Substring(prefix.Length);
                int i = rest.IndexOf('\\');
                names.Add(i < 0 ? rest : rest.Substring(0, i));
            }
        }
        return names.ToList();
    }

    private Dictionary<string, object> Key(string key)
    {
        if (!_keys.TryGetValue(key, out var k))
        {
            k = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            _keys[key] = k;
        }
        return k;
    }

    private void CheckRead()
    {
        if (DenyRead)
        {
            throw new UnauthorizedAccessException("simulated");
        }
    }

    private void CheckWrite(string name)
    {
        if (DenyWrite || string.Equals(name, DenyValue, StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException("simulated");
        }
    }
}

public sealed class FakeSystemInfo : ISystemInfo
{
    public string Chip { get; set; } = "rk3588";
    public string Board { get; set; } = "Test Board";
    public int WindowsBuild { get; set; } = 22631;
    public string FirmwareVersion { get; set; } = "0.0-test";
    public HashSet<string> PresentDrivers { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public DriverState GetDriver(string name)
    {
        bool present = PresentDrivers.Contains(name);
        return new DriverState(name, present ? "1.0.0.0" : null, present);
    }
}
