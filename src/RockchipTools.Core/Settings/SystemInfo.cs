// SPDX-License-Identifier: GPL-2.0-only
using System.Globalization;

namespace RockchipTools.Core;

public sealed record DriverState(string Name, string? Version, bool Present);

public interface ISystemInfo
{
    /// <summary>"rk3566", "rk3576", "rk3588" or "unknown".</summary>
    string Chip { get; }
    string Board { get; }
    int WindowsBuild { get; }
    string FirmwareVersion { get; }
    DriverState GetDriver(string name);
}

public static class ChipMap
{
    public const string Unknown = "unknown";

    // TO BE CONFIRMED: substrings of the firmware SystemProductName mapped to a chip.
    // Only the SoC names themselves are listed; board names must be added here
    // once the strings each firmware really reports have been checked.
    private static readonly (string Substring, string Chip)[] Table =
    {
        ("rk3566", "rk3566"),
        ("rk3576", "rk3576"),
        ("rk3588", "rk3588"),
    };

    public static string Detect(string? board)
    {
        if (string.IsNullOrEmpty(board))
        {
            return Unknown;
        }
        foreach (var (substring, chip) in Table)
        {
            if (board.Contains(substring, StringComparison.OrdinalIgnoreCase))
            {
                return chip;
            }
        }
        return Unknown;
    }
}

/// <summary>
/// MINIMAL implementation, to be extended: reads only the registry.
/// Driver version is not read yet (always null); present means the service key exists.
/// </summary>
public sealed class RegistrySystemInfo : ISystemInfo
{
    private readonly IRegistry _reg;

    public RegistrySystemInfo(IRegistry reg)
    {
        _reg = reg;
    }

    public string Board => Read(RegistryPaths.Bios, "SystemProductName") ?? ChipMap.Unknown;

    public string Chip => ChipMap.Detect(Read(RegistryPaths.Bios, "SystemProductName"));

    public string FirmwareVersion => Read(RegistryPaths.Bios, "BIOSVersion") ?? ChipMap.Unknown;

    public int WindowsBuild
    {
        get
        {
            string? s = Read(RegistryPaths.CurrentVersion, "CurrentBuildNumber");
            return int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out int b) ? b : 0;
        }
    }

    public DriverState GetDriver(string name)
    {
        bool present = false;
        try
        {
            foreach (string k in _reg.SubKeyNames(RegistryPaths.Services))
            {
                if (string.Equals(k, name, StringComparison.OrdinalIgnoreCase))
                {
                    present = true;
                    break;
                }
            }
        }
        catch (Exception e) when (e is UnauthorizedAccessException || e is IOException)
        {
            present = false;
        }
        return new DriverState(name, null, present);
    }

    private string? Read(string key, string name)
    {
        try
        {
            return _reg.ReadString(key, name);
        }
        catch (Exception e) when (e is UnauthorizedAccessException || e is IOException)
        {
            return null;
        }
    }
}
