// SPDX-License-Identifier: GPL-2.0-only
using System.Text.Json;

namespace RockchipTools.Core.Update;

// The unpacked driver package on this disk: the one the last update kept, or
// one that the setup of Windows left (docs/offline-install.md).
public static class LocalPackage
{
    private const string SumsFile = "SHA256SUMS.txt";

    public static string SetupFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), AppLayout.FolderName, "drivers");

    // Null when there is no package for this board. Files are not compared here.
    public static ReleaseVersion? VersionOf(string folder, string board)
    {
        if (!File.Exists(Path.Combine(folder, "install.cmd")) || !File.Exists(Path.Combine(folder, SumsFile)) ||
            !File.Exists(Path.Combine(folder, "boards", board + ".txt"))) return null;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, "manifest.json")));
            return ReleaseVersion.Parse(doc.RootElement.GetProperty("version").GetString());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException
            or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    public static bool HasTable(string folder) => File.Exists(Path.Combine(folder, DriverPackage.Table));

    // "interface" of its manifest.json: 1 knows /window and /keep. 0: one from before.
    public static int InterfaceOf(string folder)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, "manifest.json")));
            return doc.RootElement.TryGetProperty("interface", out var v) && v.TryGetInt32OrNull() is int n ? n : 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException) { return 0; }
    }

    // Every file of its list is there and has the right hash.
    public static bool IsWhole(string folder)
    {
        try
        {
            var sums = DriverPackage.Sums(File.ReadAllText(Path.Combine(folder, SumsFile)));
            if (!sums.ContainsKey("install.cmd")) return false;
            foreach (var (name, sha) in sums)
            {
                var file = Path.Combine(folder, name);
                if (!Machine.IsBelow(file, folder)) return false;
                using var f = File.OpenRead(file);
                if (!Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(f)).Equals(sha, StringComparison.OrdinalIgnoreCase)) return false;
            }
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    // Copies what its list names, and nothing else. False when somebody who is
    // no administrator owns one of these files or a folder above it: then the
    // list itself says nothing.
    public static bool CopyFromSetup(string from, string to, Func<string, bool> isAdmins)
    {
        try
        {
            var folders = new HashSet<string>();
            bool Good(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0 && isAdmins(path);
            if (Path.GetDirectoryName(from) is not string above || !Good(above) || !Good(from) || !Good(Path.Combine(from, SumsFile))) return false;
            foreach (var name in DriverPackage.Sums(File.ReadAllText(Path.Combine(from, SumsFile))).Keys.Append(SumsFile))
            {
                string source = Path.Combine(from, name), target = Path.Combine(to, name);
                if (!Machine.IsBelow(source, from) || !Machine.IsBelow(target, to) || !Good(source)) return false;
                for (var f = Path.GetDirectoryName(source)!; f.Length > from.Length && folders.Add(f); f = Path.GetDirectoryName(f)!)
                {
                    if (!Good(f)) return false;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(source, target, true);
            }
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
