// SPDX-License-Identifier: GPL-2.0-only
using System.IO.Compression;
using System.Text;

namespace RockchipTools.Core;

// The zip "Collect diagnostics" makes: a report in plain text, the logs, and
// files that only make sense as a whole. Only reads; what cannot be read is
// named in the report.
public static class Diagnostics
{
    private const long MaxLog = 8 << 20;

    // logs and whole: where a file is and what it is called in the zip.
    public static void Write(string target, string report, IEnumerable<(string File, string Name)> logs,
        IEnumerable<(string File, string Name)>? whole = null, IEnumerable<(string Name, byte[] Data)>? made = null)
    {
        var text = new StringBuilder(report);
        text.Append("\n===== Files\n");
        using var zip = new ZipArchive(File.Create(target), ZipArchiveMode.Create);
        // The end of a long log is the part that matters.
        foreach (var (file, name) in logs) Add(file, name, MaxLog);
        foreach (var (file, name) in whole ?? []) Add(file, name, long.MaxValue);
        foreach (var (name, data) in made ?? [])
        {
            using (var to = zip.CreateEntry(name).Open()) to.Write(data);
            text.Append(name).Append('\n');
        }
        using var w = new StreamWriter(zip.CreateEntry("report.txt").Open(), new UTF8Encoding(true));
        w.Write(text.Replace("\r\n", "\n").Replace("\n", "\r\n"));

        void Add(string file, string name, long most)
        {
            if (!File.Exists(file)) return;
            try
            {
                using var from = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (from.Length > most) from.Seek(-most, SeekOrigin.End);
                using var to = zip.CreateEntry(name).Open();
                from.CopyTo(to);
                text.Append(name).Append('\n');
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                text.Append(name).Append(": ").Append(e.GetType().Name).Append('\n');
            }
        }
    }
}
