// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Xml;

namespace RockchipTools.Core;

// The events of the System log that matter for a driver, as text. Straight
// from the API: wevtutil writes in the code page of the console.
[SupportedOSPlatform("windows")]
internal static class EventLogText
{
    private const int MaxEach = 100, MaxText = 4 << 20, Buffer = 256 << 10;
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    [DllImport("wevtapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern nint EvtQuery(nint session, string? path, string query, uint flags);
    [DllImport("wevtapi.dll", ExactSpelling = true, SetLastError = true)]
    private static extern bool EvtNext(nint results, int size, [Out] nint[] events, uint timeout, uint flags, out int count);
    [DllImport("wevtapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern bool EvtRender(nint context, nint item, uint flags, int bytes, [Out] char[] buffer, out int used, out int properties);
    [DllImport("wevtapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern nint EvtOpenPublisherMetadata(nint session, string provider, string? file, uint language, uint flags);
    [DllImport("wevtapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern bool EvtFormatMessage(nint publisher, nint item, uint id, uint count, nint values, uint flags, int chars, [Out] char[] buffer, out int used);
    [DllImport("wevtapi.dll", ExactSpelling = true)]
    private static extern bool EvtClose(nint handle);

    // Critical, error and warning; whatever their level: start, shutdown,
    // sleep, bugchecks, hardware errors, disks, new drivers and services.
    private static string Query(int days)
    {
        var time = $"TimeCreated[timediff(@SystemTime) &lt;= {days * 24L * 3600 * 1000}]";
        return "<QueryList><Query Id=\"0\" Path=\"System\">" + string.Concat(new[]
        {
            "(Level=1 or Level=2 or Level=3)",
            "Provider[@Name='Microsoft-Windows-Kernel-Power' or @Name='Microsoft-Windows-Kernel-Boot' or @Name='Microsoft-Windows-Power-Troubleshooter' or @Name='EventLog' or @Name='User32']",
            "Provider[@Name='Microsoft-Windows-WER-SystemErrorReporting' or @Name='Microsoft-Windows-WHEA-Logger' or @Name='Display' or @Name='Microsoft-Windows-UserPnp']",
            "Provider[@Name='disk' or @Name='stornvme' or @Name='storahci' or @Name='sdbus']",
            "Provider[@Name='Microsoft-Windows-Kernel-General'] and (EventID=12 or EventID=13)",
            "Provider[@Name='Service Control Manager'] and EventID=7045",
        }.Select(w => $"<Select Path=\"System\">*[System[{w} and {time}]]</Select>")) + "</Query></QueryList>";
    }

    // The newest events of a log that fit an XPath query, the newest first.
    // Empty when it cannot be read.
    public static List<EventEntry> Newest(string log, string query, int most)
    {
        var list = new List<EventEntry>();
        var results = EvtQuery(0, log, query, 0x1 | 0x200);
        if (results == 0) return list;
        var buffer = new char[Buffer];
        var items = new nint[16];
        try
        {
            while (list.Count < most && EvtNext(results, items.Length, items, 5000, 0, out var count))
            {
                for (var i = 0; i < count; i++)
                {
                    try
                    {
                        if (list.Count < most && EvtRender(0, items[i], 1, buffer.Length * 2, buffer, out var used, out _))
                            list.Add(EventEntry.Parse(new string(buffer, 0, used / 2).TrimEnd('\0')));
                    }
                    catch (XmlException) { }
                    finally { EvtClose(items[i]); }
                }
            }
        }
        finally { EvtClose(results); }
        return list;
    }

    // Null when the log cannot be read; the report has the reason.
    public static string? Read(int days, StringBuilder report)
    {
        // The channel is in the query. The newest first.
        var results = EvtQuery(0, null, Query(days), 0x1 | 0x200);
        if (results == 0)
        {
            report.Append($"the System log: error {Marshal.GetLastPInvokeError()}\n");
            return null;
        }
        var text = new StringBuilder($"The System log, the last {days} days, the newest first. Local time.\n\n");
        var clock = Stopwatch.StartNew();
        var publishers = new Dictionary<string, nint>();
        var seen = new Dictionary<(string, string), int>();
        var buffer = new char[Buffer];
        var items = new nint[32];
        var full = false;
        try
        {
            while (!full && EvtNext(results, items.Length, items, 5000, 0, out var count))
            {
                for (var i = 0; i < count; i++)
                {
                    try
                    {
                        full = full || text.Length > MaxText || clock.Elapsed > Limit;
                        if (!full) One(items[i]);
                    }
                    finally { EvtClose(items[i]); }
                }
            }
            var error = Marshal.GetLastPInvokeError();
            if (!full && error != 259) text.Append($"stopped: error {error}\n");      // 259: no more
        }
        finally
        {
            foreach (var p in publishers.Values.Where(p => p != 0)) EvtClose(p);
            EvtClose(results);
        }
        if (full) text.Append("stopped: too much for this file\n");
        foreach (var ((provider, id), n) in seen.Where(s => s.Value > MaxEach))
            text.Append($"{provider} {id}: {n} events, the last {MaxEach} are above\n");
        report.Append($"events.txt, {seen.Values.Sum(n => Math.Min(n, MaxEach))} events of the last {days} days\n");
        return text.ToString();

        void One(nint item)
        {
            if (!EvtRender(0, item, 1, buffer.Length * 2, buffer, out var used, out _)) return;
            EventEntry e;
            try { e = EventEntry.Parse(new string(buffer, 0, used / 2).TrimEnd('\0')); }
            catch (XmlException) { return; }
            // The names of the servers somebody looked for.
            if (e.Provider == "Microsoft-Windows-DNS-Client") return;
            var n = seen[(e.Provider, e.Id)] = seen.GetValueOrDefault((e.Provider, e.Id)) + 1;
            if (n > MaxEach) return;
            if (!publishers.TryGetValue(e.Provider, out var publisher))
                publishers[e.Provider] = publisher = EvtOpenPublisherMetadata(0, e.Provider, null, 0, 0);
            var message = publisher != 0 && EvtFormatMessage(publisher, item, 0, 0, 0, 1, buffer.Length, buffer, out used)
                ? new string(buffer, 0, used).TrimEnd('\0') : null;
            text.Append(e.Describe(message)).Append('\n');
        }
    }
}
