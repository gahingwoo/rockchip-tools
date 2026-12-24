// SPDX-License-Identifier: GPL-2.0-only
using System.IO.Compression;
using System.Text;

namespace RockchipTools.Core;

// The zip "Collect diagnostics" makes: a report in plain text and the logs.
// Only reads; what cannot be read is named in the report.
public static class Diagnostics
{
    private const long MaxLog = 8 << 20;

    // logs: where a file is and what it is called in the zip.
    public static void Write(string target, string report, IEnumerable<(string File, string Name)> logs)
    {
        var text = new StringBuilder(report);
        text.Append("\n===== Logs\n");
        using var zip = new ZipArchive(File.Create(target), ZipArchiveMode.Create);
        foreach (var (file, name) in logs)
        {
            if (!File.Exists(file)) continue;
            try
            {
                using var from = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                // The end of a long log is the part that matters.
                if (from.Length > MaxLog) from.Seek(-MaxLog, SeekOrigin.End);
                using var to = zip.CreateEntry(name).Open();
                from.CopyTo(to);
                text.Append(name).Append('\n');
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                text.Append(name).Append(": ").Append(e.GetType().Name).Append('\n');
            }
        }
        using var w = new StreamWriter(zip.CreateEntry("report.txt").Open(), new UTF8Encoding(true));
        w.Write(text.Replace("\r\n", "\n").Replace("\n", "\r\n"));
    }
}
