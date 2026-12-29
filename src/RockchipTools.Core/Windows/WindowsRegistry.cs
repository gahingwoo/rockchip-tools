// SPDX-License-Identifier: GPL-2.0-only
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace RockchipTools.Core;

[SupportedOSPlatform("windows")]
public sealed class WindowsRegistry : IRegistry
{
    // Always the 64 bit view, whatever this program is.
    private readonly RegistryKey _root;

    public WindowsRegistry(RegistryHive hive = RegistryHive.LocalMachine) =>
        _root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);

    private RegistryKey? Open(string key)
    {
        Work.Registry();
        return _root.OpenSubKey(key);
    }

    public uint? ReadDword(string key, string name)
    {
        using RegistryKey? k = Open(key);
        object? v = k?.GetValue(name);
        if (v != null && v is not int)
        {
            // A value of another type is not "default": say so instead of hiding it.
            throw new IOException("Registry value " + name + " is not a DWORD.");
        }
        return v is int i ? unchecked((uint)i) : (uint?)null;
    }

    public string? ReadString(string key, string name)
    {
        using RegistryKey? k = Open(key);
        return k?.GetValue(name) as string;
    }

    public byte[]? ReadBinary(string key, string name)
    {
        using RegistryKey? k = Open(key);
        return k?.GetValue(name) as byte[];
    }

    public void WriteDword(string key, string name, uint value)
    {
        using RegistryKey k = _root.CreateSubKey(key, true);
        k.SetValue(name, unchecked((int)value), RegistryValueKind.DWord);
        k.Flush();
    }

    public void DeleteValue(string key, string name)
    {
        using RegistryKey? k = _root.OpenSubKey(key, true);
        k?.DeleteValue(name, false);
    }

    public IReadOnlyList<string> ValueNames(string key)
    {
        using RegistryKey? k = Open(key);
        return k == null ? Array.Empty<string>() : k.GetValueNames();
    }

    public IReadOnlyList<string> SubKeyNames(string key)
    {
        using RegistryKey? k = Open(key);
        return k == null ? Array.Empty<string>() : k.GetSubKeyNames();
    }
}
