// SPDX-License-Identifier: GPL-2.0-only
using System.Globalization;
using System.Text.RegularExpressions;

namespace RockchipTools.Core.Devices;

// The events of Windows the graphics guard reads.
public static partial class GuardEvents
{
    public static string DwmQuery(long since) =>
        $"*[System[EventRecordID > {since} and (Provider[@Name='Dwminit'] or (Provider[@Name='Application Error'] and EventID=1000))]]";
    public const string StartQuery =
        "*[System[(Provider[@Name='Microsoft-Windows-Kernel-General'] and EventID=12) or (Provider[@Name='Microsoft-Windows-Kernel-Power'] and EventID=41)]]";

    // Null when it is none, a normal end, or the end of a remote desktop.
    public static DwmEnd? Dwm(EventEntry e)
    {
        if (e.Provider == "Application Error")
            return e.Data.Any(d => d.Value.Equals("dwm.exe", StringComparison.OrdinalIgnoreCase)) ? new DwmEnd(e.Record, Time(e), "error") : null;
        if (e.Provider != "Dwminit" || e.Data.Any(d => d.Value.Contains("Remote Display", StringComparison.OrdinalIgnoreCase))) return null;
        foreach (var (_, value) in e.Data)
        {
            var m = ExitCode().Match(value);
            if (m.Success && GuardLogic.IsNormalEnd(uint.Parse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture))) return null;
        }
        return new DwmEnd(e.Record, Time(e), "dwminit");
    }

    // newestFirst: what StartQuery finds. Kernel-General 12 is a start of
    // Windows, Kernel-Power 41 says that the one before did not end cleanly.
    // Both are written at the start, in no fixed order.
    public static LastEnd End(IReadOnlyList<EventEntry> newestFirst)
    {
        if (newestFirst.FirstOrDefault(e => e.Id == "12") is not EventEntry start) return new LastEnd(false, 0, 0);
        var dirty = newestFirst.FirstOrDefault(e => e.Id == "41" && (e.Record > start.Record ||
            (start.Record - e.Record < 50 && Time(e) >= Time(start) && Time(e) - Time(start) < TimeSpan.FromMinutes(2))));
        return dirty is null ? new LastEnd(false, 0, 0)
            : new LastEnd(true, (uint)Number(dirty, "BugcheckCode"), Number(dirty, "BugcheckParameter1"));
    }

    private static DateTime Time(EventEntry e) =>
        DateTime.TryParse(e.Time, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : default;

    private static ulong Number(EventEntry e, string name)
    {
        var text = e.Data.FirstOrDefault(d => d.Name == name).Value ?? "";
        return text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? ulong.TryParse(text.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var h) ? h : 0
            : ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
    }

    [GeneratedRegex(@"0x([0-9a-fA-F]{8})\b")]
    private static partial Regex ExitCode();
}
