// SPDX-License-Identifier: GPL-2.0-only
namespace RockchipTools.Core;

/// <summary>
/// One hive, HKEY_LOCAL_MACHINE unless said otherwise. Keys are paths below it.
/// Implementations throw UnauthorizedAccessException when access is denied.
/// </summary>
public interface IRegistry
{
    uint? ReadDword(string key, string name);
    string? ReadString(string key, string name);
    byte[]? ReadBinary(string key, string name);
    void WriteDword(string key, string name, uint value);
    void DeleteValue(string key, string name);
    IReadOnlyList<string> ValueNames(string key);
    IReadOnlyList<string> SubKeyNames(string key);
}

public interface IDeviceLocator
{
    /// <summary>Device instance path (below Enum) of the first device bound to the service, or null.</summary>
    string? FindDeviceInstance(string service);
}

/// <summary>Walks Services\&lt;service&gt;\Enum values "0", "1", ...</summary>
public sealed class RegistryDeviceLocator : IDeviceLocator
{
    private readonly IRegistry _reg;

    public RegistryDeviceLocator(IRegistry reg)
    {
        _reg = reg;
    }

    public string? FindDeviceInstance(string service)
    {
        string key = RegistryPaths.Services + "\\" + service + "\\Enum";
        for (int i = 0; i < 64; i++)
        {
            string? inst = _reg.ReadString(key, i.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (inst == null)
            {
                break;
            }
            if (inst.Length > 0)
            {
                return inst;
            }
        }
        return null;
    }
}

public static class RegistryPaths
{
    public const string Services = "SYSTEM\\CurrentControlSet\\Services";
    public const string Enum = "SYSTEM\\CurrentControlSet\\Enum";
    public const string Bios = "HARDWARE\\DESCRIPTION\\System\\BIOS";
    public const string CurrentVersion = "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion";
}
