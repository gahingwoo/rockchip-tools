// SPDX-License-Identifier: GPL-2.0-only
using System.Globalization;
using System.Text;

namespace RockchipTools.Core;

// How much this process has done since it started. A slow board pays for all
// of it, so the start is judged by these numbers as well as by its time.
public readonly record struct WorkDone(long Processes, long Requests, long Files, long Bytes, long Registry);

public static class Work
{
    private static long s_processes, s_requests, s_files, s_bytes, s_registry;

    public static WorkDone Now => new(Interlocked.Read(ref s_processes), Interlocked.Read(ref s_requests),
        Interlocked.Read(ref s_files), Interlocked.Read(ref s_bytes), Interlocked.Read(ref s_registry));

    public static void Process() => Interlocked.Increment(ref s_processes);
    public static void Request() => Interlocked.Increment(ref s_requests);
    public static void Registry() => Interlocked.Increment(ref s_registry);

    public static void File(long bytes)
    {
        Interlocked.Increment(ref s_files);
        Interlocked.Add(ref s_bytes, bytes);
    }
}

// The file of --startup-times: one JSON object on a line for each event, with
// the milliseconds since Windows made the process. more: numbers of the caller.
public sealed class StartupLog(string file, DateTime processStart, Func<IEnumerable<(string Name, double Value)>>? more = null)
{
    private readonly StringBuilder _text = new();
    private readonly object _gate = new();

    public void Mark(string what, string? page = null)
    {
        var ms = (DateTime.UtcNow - processStart).TotalMilliseconds;
        var w = Work.Now;
        var line = new StringBuilder();
        line.Append("{\"ms\":").Append(Number(ms)).Append(",\"event\":\"").Append(what).Append('"');
        if (page is not null) line.Append(",\"page\":\"").Append(page).Append('"');
        foreach (var (name, value) in new (string, double)[]
            { ("processes", w.Processes), ("requests", w.Requests), ("files", w.Files), ("bytes", w.Bytes), ("registry", w.Registry) }
            .Concat(more?.Invoke() ?? []))
            line.Append(",\"").Append(name).Append("\":").Append(Number(value));
        line.Append("}\n");
        lock (_gate) _text.Append(line);
    }

    // Not with each mark: writing would be a part of what is measured.
    public void Save()
    {
        lock (_gate)
        {
            try { System.IO.File.WriteAllText(file, _text.ToString()); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    private static string Number(double n) => Math.Round(n, 1).ToString(CultureInfo.InvariantCulture);
}
