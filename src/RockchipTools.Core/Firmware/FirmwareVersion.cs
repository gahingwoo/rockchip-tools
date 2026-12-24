// SPDX-License-Identifier: GPL-2.0-only
namespace RockchipTools.Core.Firmware;

// Semantic version from a release tag: v0.7.0, 0.6.2, 0.3.0-tspi3m.1.
public sealed record FirmwareVersion(int Major, int Minor, int Patch, string? PreRelease)
    : IComparable<FirmwareVersion>
{
    public bool IsPreRelease => PreRelease is not null;

    public static bool TryParse(string? text, out FirmwareVersion version)
    {
        version = new FirmwareVersion(0, 0, 0, null);
        if (string.IsNullOrWhiteSpace(text))
            return false;
        var s = text.Trim();
        if (s.StartsWith('v') || s.StartsWith('V'))
            s = s[1..];
        var plus = s.IndexOf('+');
        if (plus >= 0)
            s = s[..plus];
        string? pre = null;
        var dash = s.IndexOf('-');
        if (dash >= 0)
        {
            pre = s[(dash + 1)..];
            s = s[..dash];
            if (pre.Length == 0)
                return false;
        }
        var parts = s.Split('.');
        if (parts.Length is < 2 or > 3)
            return false;
        var n = new int[3];
        for (var i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length == 0 || !parts[i].All(char.IsAsciiDigit) || !int.TryParse(parts[i], out n[i]))
                return false;
        }
        version = new FirmwareVersion(n[0], n[1], n[2], pre);
        return true;
    }

    // A release without a pre-release part is newer than one with it.
    public int CompareTo(FirmwareVersion? other)
    {
        if (other is null)
            return 1;
        var c = Major.CompareTo(other.Major);
        if (c == 0) c = Minor.CompareTo(other.Minor);
        if (c == 0) c = Patch.CompareTo(other.Patch);
        if (c != 0) return c;
        if (PreRelease is null) return other.PreRelease is null ? 0 : 1;
        if (other.PreRelease is null) return -1;
        return ComparePreRelease(PreRelease, other.PreRelease);
    }

    // Dot separated parts; two numbers compare as numbers (tspi3m.10 > tspi3m.2).
    private static int ComparePreRelease(string a, string b)
    {
        var x = a.Split('.');
        var y = b.Split('.');
        for (var i = 0; i < Math.Min(x.Length, y.Length); i++)
        {
            var c = ulong.TryParse(x[i], out var p) && ulong.TryParse(y[i], out var q)
                ? p.CompareTo(q)
                : string.CompareOrdinal(x[i], y[i]);
            if (c != 0) return c;
        }
        return x.Length.CompareTo(y.Length);
    }

    public override string ToString() =>
        PreRelease is null ? $"{Major}.{Minor}.{Patch}" : $"{Major}.{Minor}.{Patch}-{PreRelease}";
}
