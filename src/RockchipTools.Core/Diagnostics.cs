// SPDX-License-Identifier: GPL-2.0-only
using System.IO.Compression;
using System.Text;
using System.Text.Unicode;

namespace RockchipTools.Core;

// The zip "Collect diagnostics" makes: a report in plain text, the logs, and
// files that only make sense as a whole. Only reads; what cannot be read is
// named in the report.
public static class Diagnostics
{
    private const long MaxLog = 8 << 20;

    // logs and whole: where a file is and what it is called in the zip. With a
    // masker the report, the texts and the logs go through it.
    public static void Write(string target, string report, IEnumerable<(string File, string Name)> logs,
        IEnumerable<(string File, string Name)>? whole = null, IEnumerable<(string Name, byte[] Data)>? made = null,
        IEnumerable<(string Name, string Text)>? texts = null, Masker? masker = null)
    {
        var list = new StringBuilder(report);
        list.Append("\n===== Files\n");
        using var zip = new ZipArchive(File.Create(target), ZipArchiveMode.Create);
        foreach (var (file, name) in logs) Add(file, name, MaxLog, masker);
        foreach (var (file, name) in whole ?? []) Add(file, name, long.MaxValue, null);
        foreach (var (name, data) in made ?? [])
        {
            using (var to = zip.CreateEntry(name).Open()) to.Write(data);
            list.Append(name).Append('\n');
        }
        foreach (var (name, text) in texts ?? [])
        {
            AddText(name, text);
            list.Append(name).Append('\n');
        }
        AddText("report.txt", list.ToString());

        void AddText(string name, string text)
        {
            text = masker?.Mask(text) ?? text;
            using var w = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(true));
            w.Write(text.Replace("\r\n", "\n").Replace("\n", "\r\n"));
        }

        // The end of a long log is the part that matters.
        void Add(string file, string name, long most, Masker? mask)
        {
            if (!File.Exists(file)) return;
            try
            {
                using var from = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var masked = mask?.Mask(ReadEnd(from, most));
                if (masked is null && from.Length > most) from.Seek(-most, SeekOrigin.End);
                using var to = zip.CreateEntry(name).Open();
                if (masked is null) from.CopyTo(to);
                else to.Write(Encoding.UTF8.GetBytes(masked));
                list.Append(name).Append('\n');
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                list.Append(name).Append(": ").Append(e.GetType().Name).Append('\n');
            }
        }
    }

    // Logs are UTF-8, UTF-16 (PowerShell) or in the code page of Windows, and
    // one file can have lines of both kinds.
    private static string ReadEnd(FileStream from, long most)
    {
        var wide = (from.ReadByte(), from.ReadByte()) switch
        {
            (0xFF, 0xFE) => Encoding.Unicode,
            (0xFE, 0xFF) => Encoding.BigEndianUnicode,
            _ => null,
        };
        var cut = from.Length > most;
        from.Position = cut ? (from.Length - most) & ~1L : 0;
        using var memory = new MemoryStream();
        from.CopyTo(memory);
        ReadOnlySpan<byte> rest = memory.GetBuffer().AsSpan(0, (int)memory.Length);
        var text = new StringBuilder();
        if (wide is not null) text.Append(wide.GetString(rest));
        else
        {
            var old = CodePagesEncodingProvider.Instance.GetEncoding(0) ?? Encoding.Latin1;
            while (!rest.IsEmpty)
            {
                var end = rest.IndexOf((byte)'\n') + 1;
                var line = end > 0 ? rest[..end] : rest;
                text.Append((Utf8.IsValid(line) ? Encoding.UTF8 : old).GetString(line));
                rest = rest[line.Length..];
            }
        }
        var all = text.ToString();
        // Half a line can have half a name.
        return cut ? all[(all.IndexOf('\n') + 1)..] : all.TrimStart('\uFEFF');
    }
}
