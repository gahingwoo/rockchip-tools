// SPDX-License-Identifier: GPL-2.0-only
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace RockchipTools.Core.Update;

// DriverVer of an INF. Windows ranks two drivers for one device by date,
// then by version.
public sealed record DriverVer(DateOnly Date, Version Version) : IComparable<DriverVer>
{
    public int CompareTo(DriverVer? other)
    {
        if (other is null) return 1;
        var c = Date.CompareTo(other.Date);
        return c != 0 ? c : Version.CompareTo(other.Version);
    }

    public override string ToString() => Version.ToString();

    // The DriverVer line of an INF, null without one.
    public static DriverVer? FromInf(byte[] inf)
    {
        using var reader = new StreamReader(new MemoryStream(inf), Encoding.Latin1, true);
        while (reader.ReadLine() is string raw)
        {
            var semicolon = raw.IndexOf(';');
            var line = (semicolon >= 0 ? raw[..semicolon] : raw).Trim();
            if (!line.StartsWith("DriverVer", StringComparison.OrdinalIgnoreCase)) continue;
            var equals = line.IndexOf('=');
            if (equals < 0 || line[9..equals].Trim().Length > 0) continue;
            var parts = line[(equals + 1)..].Split(',');
            return Create(parts[0], parts.Length > 1 ? parts[1] : null);
        }
        return null;
    }

    // date as Windows writes it: 12/24/2026 in an INF, 12-24-2026 in the registry.
    public static DriverVer? Create(string? date, string? version)
    {
        var d = (date ?? "").Trim().Replace('-', '/').Split('/');
        if (d.Length != 3 ||
            !int.TryParse(d[0], NumberStyles.None, CultureInfo.InvariantCulture, out var month) ||
            !int.TryParse(d[1], NumberStyles.None, CultureInfo.InvariantCulture, out var day) ||
            !int.TryParse(d[2], NumberStyles.None, CultureInfo.InvariantCulture, out var year) ||
            year is < 1 or > 9999 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month))
            return null;
        var n = new int[4];
        var parts = (version ?? "").Trim().Split('.');
        for (var i = 0; i < Math.Min(4, parts.Length); i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out n[i])) n[i] = 0;
        }
        return new DriverVer(new DateOnly(year, month, day), new Version(n[0], n[1], n[2], n[3]));
    }
}

// One INF of the package that is meant for this board and Windows. Ver is
// null while it was not read.
public sealed record PackageDriver(string Dir, string What, string Inf, string Sha256, DriverVer? Ver);

// What the driver package holds for one board: read from the zip, on disk or
// on the server.
public sealed record DriverPackage(string Version, IReadOnlyList<PackageDriver> Drivers)
{
    // The GPU table of the RK3588, since 0.9.4. Null: written down before this was looked for.
    public const string Table = "acpi/rk3588-gpu.aml";
    public bool? HasTable { get; init; }

    private const int MaxEntry = 4 << 20;

    // needVer says for which INF hashes the version is wanted: one more small
    // read for each.
    public static DriverPackage Read(Stream zipFile, string boardId, int windowsBuild, Func<string, bool> needVer)
    {
        try
        {
            using var zip = new ZipArchive(zipFile, ZipArchiveMode.Read, true);
            var entries = zip.Entries.ToDictionary(e => e.FullName.Replace('\\', '/'), StringComparer.OrdinalIgnoreCase);
            var manifest = entries.Keys.FirstOrDefault(k =>
                k.EndsWith("/manifest.json", StringComparison.OrdinalIgnoreCase) && k.Count(c => c == '/') == 1)
                ?? throw new UpdateException("bad_package", "no manifest.json");
            var top = manifest[..(manifest.IndexOf('/') + 1)];
            byte[] Entry(string name) => ReadEntry(entries.TryGetValue(top + name, out var e)
                ? e : throw new UpdateException("bad_package", "no " + name));

            if (!entries.ContainsKey($"{top}boards/{boardId}-builds.txt")) throw new UpdateException("no_board_in_package");
            var dirs = Selected(Encoding.UTF8.GetString(Entry($"boards/{boardId}-builds.txt")), windowsBuild);
            var sums = Sums(Encoding.UTF8.GetString(Entry("SHA256SUMS.txt")));
            using var doc = JsonDocument.Parse(Entry("manifest.json"));
            var version = doc.RootElement.GetProperty("version").GetString() ?? "";
            var list = new List<PackageDriver>();
            foreach (var d in doc.RootElement.GetProperty("drivers").EnumerateArray())
            {
                var dir = d.GetProperty("dir").GetString() ?? "";
                if (!dirs.Contains(dir)) continue;
                var what = d.TryGetProperty("what", out var w) ? w.GetString() ?? dir : dir;
                foreach (var i in d.GetProperty("infs").EnumerateArray())
                {
                    var inf = i.GetString() ?? "";
                    if (!sums.TryGetValue($"drivers/{dir}/{inf}", out var sha)) continue;
                    list.Add(new PackageDriver(dir, what, inf, sha,
                        needVer(sha) ? DriverVer.FromInf(Entry($"drivers/{dir}/{inf}")) : null));
                }
            }
            return new DriverPackage(version, list) { HasTable = entries.ContainsKey(top + Table) };
        }
        catch (Exception e) when (e is InvalidDataException or JsonException or KeyNotFoundException
            or InvalidOperationException or ArgumentException)
        {
            throw new UpdateException("bad_package", e.Message);
        }
    }

    private static byte[] ReadEntry(ZipArchiveEntry entry)
    {
        if (entry.Length > MaxEntry) throw new UpdateException("bad_package", entry.FullName + " is too large");
        using var s = entry.Open();
        using var m = new MemoryStream();
        s.CopyTo(m);
        return m.ToArray();
    }

    // "<dir> <first build> <last build>" on each line.
    private static HashSet<string> Selected(string text, int build)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in text.Split('\n'))
        {
            var p = line.Trim().Split('\t');
            if (p.Length >= 3 && !p[0].StartsWith('#') && int.TryParse(p[1], out var a) && int.TryParse(p[2], out var b) &&
                build >= a && build <= b) set.Add(p[0]);
        }
        return set;
    }

    internal static Dictionary<string, string> Sums(string text)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in text.Split('\n'))
        {
            var l = line.Trim();
            if (l.Length > 66 && l[64] == ' ') map[l[65..].TrimStart(' ', '*').Replace('\\', '/')] = l[..64].ToLowerInvariant();
        }
        return map;
    }
}

// One driver package Windows holds (oemNN.inf). InUse: a device runs with it.
public sealed record InstalledDriver(string Oem, string Inf, string StoreFolder, string Sha256, DriverVer? Ver, bool InUse)
{
    // The name Device Manager shows, when a device uses it.
    public string? Name { get; init; }

    // It is for a device that exists on Rockchip boards only. The signer is
    // not looked at.
    public bool IsForRockchip { get; init; }
}

// What was in an INF, so that the same file is read and hashed once only while
// the program runs. For the window; the helper reads everything each time.
public sealed class InfMemory
{
    private readonly Dictionary<string, (long Size, DateTime Written, DateTime Made, InfContent Content)> _files = new(StringComparer.OrdinalIgnoreCase);

    // Two pages that ask at once: the second gets what the first has read.
    internal object Gate { get; } = new();

    internal InfContent? Get(FileInfo file, Func<string, InfContent?> read)
    {
        if (_files.TryGetValue(file.FullName, out var f) &&
            (f.Size, f.Written, f.Made) == (file.Length, file.LastWriteTimeUtc, file.CreationTimeUtc)) return f.Content;
        if (read(file.FullName) is not InfContent content) return null;
        _files[file.FullName] = (file.Length, file.LastWriteTimeUtc, file.CreationTimeUtc, content);
        return content;
    }
}

public sealed record InfContent(string Sha, DriverVer? Ver, long Size, bool IsForRockchip);

public static class InstalledDrivers
{
    public const string Classes = @"SYSTEM\CurrentControlSet\Control\Class";

    // From the registry, %SystemRoot%\INF and the driver store, so it says what
    // Windows has, not what some installer once wrote down. Windows renames an
    // INF to oemNN.inf; its own name is that of its folder in the store,
    // "name.inf_arm64_0123456789abcdef", which holds the same file.
    public static IReadOnlyList<InstalledDriver> Read(IRegistry registry, string infFolder, string storeFolder, InfMemory? memory = null)
    {
        lock (memory?.Gate ?? new object()) return ReadNow(registry, infFolder, storeFolder, memory ?? new InfMemory());
    }

    private static IReadOnlyList<InstalledDriver> ReadNow(IRegistry registry, string infFolder, string storeFolder, InfMemory memory)
    {
        var used = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var cls in registry.SubKeyNames(Classes))
        {
            foreach (var n in registry.SubKeyNames($@"{Classes}\{cls}"))
            {
                if (!n.All(char.IsAsciiDigit)) continue;
                if (registry.ReadString($@"{Classes}\{cls}\{n}", "InfPath") is string inf)
                    used[inf] = registry.ReadString($@"{Classes}\{cls}\{n}", "DriverDesc");
            }
        }
        var oems = new List<(string Oem, InfContent Inf)>();
        foreach (var file in Files(infFolder, "oem*.inf"))
        {
            if (memory.Get(file, Content) is InfContent c) oems.Add((file.Name, c));
        }
        var sizes = oems.Select(o => o.Inf.Size).ToHashSet();
        var names = new Dictionary<string, (string Inf, string Folder)>();
        foreach (var folder in oems.Count > 0 ? Folders(storeFolder) : [])
        {
            var name = Path.GetFileName(folder);
            var end = name.IndexOf(".inf_", StringComparison.OrdinalIgnoreCase);
            if (end < 0) continue;
            var inf = name[..(end + 4)];
            var file = new FileInfo(Path.Combine(folder, inf));
            // Hundreds of folders are Windows' own: the size tells most apart.
            if (file.Exists && sizes.Contains(file.Length) && memory.Get(file, Content) is InfContent c) names[c.Sha] = (inf, name);
        }
        var list = new List<InstalledDriver>();
        foreach (var o in oems)
        {
            if (names.TryGetValue(o.Inf.Sha, out var n))
                list.Add(new InstalledDriver(o.Oem, n.Inf, n.Folder, o.Inf.Sha, o.Inf.Ver, used.ContainsKey(o.Oem))
                    { Name = used.GetValueOrDefault(o.Oem), IsForRockchip = o.Inf.IsForRockchip });
        }
        return Storage(registry, list);
    }

    // The driver of the disk Windows runs from is not installed again by an
    // update: install.cmd points its service at the new file, and the device
    // keeps the old INF. What runs is what the service names.
    private static List<InstalledDriver> Storage(IRegistry registry, List<InstalledDriver> list)
    {
        foreach (var inf in list.Where(d => d.InUse).Select(d => d.Inf).Distinct(StringComparer.OrdinalIgnoreCase).ToList())
        {
            var image = registry.ReadString(
                $@"SYSTEM\CurrentControlSet\Services\{Path.GetFileNameWithoutExtension(inf)}", "ImagePath");
            bool Runs(InstalledDriver d) =>
                image!.Contains($@"\FileRepository\{d.StoreFolder}\", StringComparison.OrdinalIgnoreCase);
            bool Mine(InstalledDriver d) => d.Inf.Equals(inf, StringComparison.OrdinalIgnoreCase);
            if (image is null || !list.Any(d => Mine(d) && Runs(d))) continue;
            var name = list.First(d => Mine(d) && d.InUse).Name;
            for (var i = 0; i < list.Count; i++)
            {
                if (Mine(list[i])) list[i] = list[i] with { InUse = Runs(list[i]), Name = Runs(list[i]) ? name : null };
            }
        }
        return list;
    }

    private static string Hash(byte[] data) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data)).ToLowerInvariant();

    private static InfContent? Content(string file) =>
        Bytes(file) is byte[] data ? new InfContent(Hash(data), DriverVer.FromInf(data), data.Length,
            new StreamReader(new MemoryStream(data), Encoding.Latin1, true).ReadToEnd().Contains(@"ACPI\RKCP", StringComparison.OrdinalIgnoreCase)) : null;

    private static byte[]? Bytes(string file)
    {
        try
        {
            var data = File.ReadAllBytes(file);
            Work.File(data.Length);
            return data;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    // With size and times, which the listing of a folder brings along.
    private static FileInfo[] Files(string folder, string pattern) =>
        Directory.Exists(folder) ? new DirectoryInfo(folder).GetFiles(pattern) : [];

    private static string[] Folders(string folder) =>
        Directory.Exists(folder) ? Directory.GetDirectories(folder) : [];
}

public enum DriverChange { Same, Newer, Older, Missing }

// Newer: the package has a newer one than Windows.
public sealed record DriverDifference(PackageDriver Package, InstalledDriver? Installed, DriverChange State);

public static class DriverComparison
{
    // worproject's USB 2.0 driver outranks ours. Where it runs the host, the
    // package's script leaves ours out, so the staged copy of ours stays as old
    // as it is: that is no update.
    private const string OurUsb = "rkcp0d20-ehci.inf", TheirUsb = "usbehci_nointerlocked.inf";

    public static IReadOnlyList<DriverDifference> Compare(DriverPackage package, IReadOnlyList<InstalledDriver> installed)
    {
        bool Runs(string inf) => installed.Any(i => i.InUse && i.Inf.Equals(inf, StringComparison.OrdinalIgnoreCase));
        var theirUsb = Runs(TheirUsb) && !Runs(OurUsb);
        var list = new List<DriverDifference>();
        foreach (var p in package.Drivers)
        {
            if (theirUsb && p.Inf.Equals(OurUsb, StringComparison.OrdinalIgnoreCase)) continue;
            var mine = installed.Where(i => i.Inf.Equals(p.Inf, StringComparison.OrdinalIgnoreCase)).ToList();
            // The one a device uses; else the newest that waits in the store.
            var now = mine.OrderByDescending(i => i.InUse).ThenByDescending(i => i.Ver).FirstOrDefault();
            // The same INF in the store and not in use yet waits for a restart.
            var same = mine.FirstOrDefault(i => i.Sha256 == p.Sha256);
            var state = same is not null ? DriverChange.Same
                : now is null ? DriverChange.Missing
                : p.Ver is null || now.Ver is null || p.Ver.CompareTo(now.Ver) > 0 ? DriverChange.Newer
                : DriverChange.Older;
            list.Add(new DriverDifference(p, now, state));
        }
        return list;
    }
}
