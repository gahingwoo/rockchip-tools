// SPDX-License-Identifier: GPL-2.0-only
namespace RockchipTools.Core.Update;

// A version from a release tag, a file name or the running firmware:
// 0.8.3, v1.1-tspi4m.2, 0.1.0-ci.45, rk3576-TaishanPi3M-0.7.0.
public sealed record ReleaseVersion(int Major, int Minor, int Patch, string? Suffix) : IComparable<ReleaseVersion>
{
    private static readonly string[] PreReleaseNames = ["ci", "rc", "alpha", "beta", "pre", "preview", "dev"];

    // True for a suffix that says so. A board suffix (tspi4m.2) does not.
    public bool IsPreRelease
    {
        get
        {
            if (Suffix is null) return false;
            var first = Suffix.Split('.', '-')[0].TrimEnd("0123456789".ToCharArray());
            return PreReleaseNames.Contains(first, StringComparer.OrdinalIgnoreCase);
        }
    }

    public static ReleaseVersion? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var s = text.Trim();
        if (s.Length > 80) return null;
        if (s[0] is 'v' or 'V') s = s[1..];
        var plus = s.IndexOf('+');
        if (plus >= 0) s = s[..plus];
        string? suffix = null;
        var dash = s.IndexOf('-');
        if (dash >= 0)
        {
            suffix = s[(dash + 1)..];
            s = s[..dash];
            if (suffix.Length == 0 || !suffix.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-')) return null;
        }
        var parts = s.Split('.');
        if (parts.Length is < 2 or > 3) return null;
        var n = new int[3];
        for (var i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length == 0 || !parts[i].All(char.IsAsciiDigit) || !int.TryParse(parts[i], out n[i])) return null;
        }
        return new ReleaseVersion(n[0], n[1], n[2], suffix);
    }

    // The firmware's own version text starts with chip and board on some boards.
    public static ReleaseVersion? ParseFirmware(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = word.Split('-');
            for (var i = 0; i < parts.Length; i++)
            {
                if (Parse(parts[i]) is not null && Parse(string.Join('-', parts[i..])) is ReleaseVersion v) return v;
            }
        }
        return null;
    }

    // A version without a suffix is newer than the same one with it.
    public int CompareTo(ReleaseVersion? other)
    {
        if (other is null) return 1;
        var c = Major.CompareTo(other.Major);
        if (c == 0) c = Minor.CompareTo(other.Minor);
        if (c == 0) c = Patch.CompareTo(other.Patch);
        if (c != 0) return c;
        if (Suffix is null) return other.Suffix is null ? 0 : 1;
        return other.Suffix is null ? -1 : CompareText(Suffix, other.Suffix);
    }

    // Runs of digits compare as numbers: rc10 is newer than rc2.
    private static int CompareText(string a, string b)
    {
        int i = 0, j = 0;
        while (i < a.Length && j < b.Length)
        {
            if (char.IsAsciiDigit(a[i]) && char.IsAsciiDigit(b[j]))
            {
                var x = Digits(a, ref i);
                var y = Digits(b, ref j);
                var c = x.Length != y.Length ? x.Length.CompareTo(y.Length) : string.CompareOrdinal(x, y);
                if (c != 0) return Math.Sign(c);
            }
            else
            {
                if (a[i] != b[j]) return a[i].CompareTo(b[j]);
                i++;
                j++;
            }
        }
        return (a.Length - i).CompareTo(b.Length - j);
    }

    private static string Digits(string s, ref int i)
    {
        var start = i;
        while (i < s.Length && char.IsAsciiDigit(s[i])) i++;
        return s[start..i].TrimStart('0');
    }

    public override string ToString() =>
        Suffix is null ? $"{Major}.{Minor}.{Patch}" : $"{Major}.{Minor}.{Patch}-{Suffix}";
}
