// SPDX-License-Identifier: GPL-2.0-only
using System.Runtime.Versioning;
using System.Text;
using System.Text.RegularExpressions;
using RockchipTools.Core.Update;

namespace RockchipTools.Core;

// What the zip with the diagnostics has besides the logs of the installers.
[SupportedOSPlatform("windows")]
internal static class DiagnosticFiles
{
    private const long MaxDump = 8 << 20;
    private const int MaxDumps = 5, Days = 14;
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(1);

    // The EDID of every monitor that is connected now, without serial numbers.
    public static async Task<List<(string Name, byte[] Data)>> MonitorsAsync(
        IRegistry machine, IProgramRunner runner, string system, StringBuilder report)
    {
        var lines = new StringBuilder();
        await runner.RunAsync(Path.Combine(system, "pnputil.exe"), "/enum-devices /connected", system,
            l => lines.Append(l).Append('\n'), Limit).ConfigureAwait(false);
        var found = new List<(string, byte[])>();
        // pnputil speaks the language of Windows, the names of devices do not.
        foreach (Match m in Regex.Matches(lines.ToString(), @"\bDISPLAY\\([^\\\s]+)\\\S+", RegexOptions.IgnoreCase))
        {
            byte[]? edid;
            try { edid = machine.ReadBinary($@"{RegistryPaths.Enum}\{m.Value}\Device Parameters", "EDID"); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { edid = null; }
            report.Append(m.Groups[1].Value).Append(edid is null ? ": no EDID" : $": EDID of {edid.Length} bytes").Append('\n');
            if (edid is not null) found.Add(($"edid/{found.Count + 1}-{m.Groups[1].Value}.bin", Edid.WithoutSerial(edid)));
        }
        return found;
    }

    // The names of all crash dumps, and the latest small ones. Windows shows
    // the folder to administrators only.
    public static List<(string File, string Name)> Dumps(string windows, StringBuilder report)
    {
        var take = new List<(string, string)>();
        try
        {
            var full = new FileInfo(Path.Combine(windows, "MEMORY.DMP"));
            if (full.Exists) report.Append($"{full.Name} {full.Length >> 20} MB {full.LastWriteTime:s}, not in this file\n");
            var folder = new DirectoryInfo(Path.Combine(windows, "Minidump"));
            if (!folder.Exists) report.Append("no Minidump folder\n");
            else
            {
                foreach (var f in folder.EnumerateFiles("*.dmp").OrderByDescending(f => f.LastWriteTimeUtc))
                {
                    report.Append($"{f.Name} {f.Length >> 10} KB {f.LastWriteTime:s}\n");
                    if (f.Length <= MaxDump && take.Count < MaxDumps) take.Add((f.FullName, "minidump/" + f.Name));
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            report.Append($"{e.GetType().Name}: for the dumps run \"rktool diagnostics\" as administrator\n");
        }
        return take;
    }

    // The System log, the last days of it. A log in use cannot be copied, and
    // only Windows itself may read the file.
    public static async Task<bool> EventsAsync(string target, IProgramRunner runner, string system, StringBuilder report)
    {
        var code = await runner.RunAsync(Path.Combine(system, "wevtutil.exe"),
            $"epl System \"{target}\" \"/q:*[System[TimeCreated[timediff(@SystemTime) <= {Days * 24L * 3600 * 1000}]]]\" /ow:true",
            system, l => report.Append(l).Append('\n'), Limit).ConfigureAwait(false);
        var ok = code == 0 && File.Exists(target);
        report.Append(ok ? $"System.evtx, the last {Days} days\n" : $"wevtutil: {code}\n");
        return ok;
    }

    public static void Remove(string file)
    {
        try { File.Delete(file); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
