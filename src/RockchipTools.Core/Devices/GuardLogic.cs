// SPDX-License-Identifier: GPL-2.0-only
namespace RockchipTools.Core.Devices;

// One end of dwm.exe, the program that draws the desktop. Source: which kind
// of event; one end can give one of each.
public sealed record DwmEnd(long Record, DateTime Time, string Source);

// A start of Windows. Version: of the graphics driver, null when the adapter
// was off or not there. Reached: the desktop was drawn for two minutes
// without a break. Setup: that was during the first setup of Windows.
public sealed record GuardBoot(string? Version, bool Reached, bool Setup);

// By: "guard" or "user". Reason: "dwm", "boots" or "bugcheck".
// By: guard, user (in Windows) or firmware (its menu).
public sealed record GraphicsOff(string By, string? Reason, string? Version, DateTimeOffset When);

public sealed record GuardState
{
    // The driver version with which Windows was once fine to the end.
    public string? Good { get; init; }
    // The version the guard has turned off. It does so once.
    public string? Acted { get; init; }
    public GraphicsOff? Off { get; init; }
    public GuardBoot? Boot { get; init; }
    // Starts in a row that went wrong with CountedFor.
    public string? CountedFor { get; init; }
    public int Fails { get; init; }
    public int Crashes { get; init; }
    // Events of the Application log up to here are from before this start.
    public long Since { get; init; }
}

// What the graphics guard decides, without Windows (docs/drivers.md).
public static class GuardLogic
{
    public const int DwmEnds = 5, BootsInARow = 2;
    public static readonly TimeSpan Within = TimeSpan.FromMinutes(3), Stable = TimeSpan.FromMinutes(2);

    // A new start. unclean: the one before did not end with a shutdown.
    public static GuardState NewBoot(GuardState s, string? version, bool unclean, long since)
    {
        var last = s.Boot;
        s = s with { Boot = new GuardBoot(version, false, false), Since = since };
        if (last?.Version is null || version is null) return s with { CountedFor = null, Fails = 0, Crashes = 0 };
        if (last is { Reached: true, Setup: false } && !unclean && last.Version == version) s = s with { Good = version };
        // A driver that was exchanged begins to count anew.
        var same = s.CountedFor == version;
        return s with
        {
            CountedFor = version,
            Fails = !last.Reached && unclean ? (same ? s.Fails : 0) + 1 : 0,
            Crashes = unclean && same ? s.Crashes : 0,
        };
    }

    // The end of the start before was a crash or not, and by the graphics driver or not.
    public static GuardState Crash(GuardState s, bool byGraphics) => s with { Crashes = byGraphics ? s.Crashes + 1 : 0 };

    public static bool IsBurst(IReadOnlyList<DwmEnd> ends) =>
        ends.GroupBy(e => e.Source).Any(g =>
        {
            var times = g.OrderBy(e => e.Record).Select(e => e.Time).ToList();
            // The clock may be set in between, in either direction.
            return Enumerable.Range(0, Math.Max(0, times.Count - DwmEnds + 1)).Any(i => (times[i + DwmEnds - 1] - times[i]).Duration() <= Within);
        });

    // Why the adapter has to be turned off now, or null.
    public static string? Decide(GuardState s, string? version, IReadOnlyList<DwmEnd> ends) =>
        version is null || s.Good == version || s.Acted == version ? null
        : IsBurst(ends) ? "dwm"
        : s.CountedFor == version && s.Crashes >= BootsInARow ? "bugcheck"
        : s.CountedFor == version && s.Fails >= BootsInARow ? "boots"
        : null;

    public static GuardState Act(GuardState s, string version, string reason, DateTimeOffset now) => s with
    {
        Acted = version, Off = new GraphicsOff("guard", reason, version, now), Boot = new GuardBoot(null, false, false), Fails = 0, Crashes = 0,
    };

    public static GuardState TurnedOffByUser(GuardState s, string? version, DateTimeOffset now) => s with
    {
        Off = new GraphicsOff("user", null, version, now), Boot = null, Fails = 0, Crashes = 0,
    };

    // Turned on by hand, or installed again: it is watched as if it were new.
    public static GuardState Rearm(GuardState s) => new() { Since = s.Since };

    // Crashes that are the graphics driver's by their number: VIDEO_TDR_FAILURE,
    // VIDEO_SCHEDULER_INTERNAL_ERROR, VIDEO_MEMORY_MANAGEMENT_INTERNAL,
    // VIDEO_DXGKRNL_FATAL_ERROR.
    public static bool IsGraphicsCrash(uint code) => code is 0x116 or 0x119 or 0x10E or 0x113;

    // Exit codes of a dwm.exe that was asked to end: sign out, shutdown.
    public static bool IsNormalEnd(uint code) => code is 0 or 0x40010004 or 0xC00002FE or 0xD00002FE;
}
