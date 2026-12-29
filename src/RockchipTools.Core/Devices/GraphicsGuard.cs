// SPDX-License-Identifier: GPL-2.0-only
namespace RockchipTools.Core.Devices;

// How the start before this one ended. Code: of a crash, 0 without one.
public sealed record LastEnd(bool Unclean, uint Code, ulong FirstParameter);

// What the guard needs of Windows.
public interface IGuardSystem
{
    // True once in the life of a started Windows.
    bool IsFirstRun();
    LastEnd LastEnd();
    // The adapter with a driver of ours, or null.
    DriverDevice? Adapter();
    long NewestRecord();
    IReadOnlyList<DwmEnd> DwmEnds(long since);
    // The dwm.exe of the screen, or null.
    int? DwmProcess();
    // The first setup still runs. MayRestart: not now, setup would fail for good.
    bool IsSetup();
    bool MayRestart();
    // Null while there is no dump of that crash.
    bool? DumpNamesGraphics(LastEnd end);
    bool TurnOff(DriverDevice adapter);
    void Restart();
    TimeSpan Clock { get; }
    DateTimeOffset Now { get; }
    Task WaitAsync(TimeSpan time);
    void Log(string text);
}

// Runs at the start of Windows and when dwm.exe ended. It watches until the
// desktop was there for two minutes, and is gone then. When the graphics
// driver clearly does not work, it turns the adapter off and restarts once.
public sealed class GraphicsGuard(IGuardSystem system, GuardStore store)
{
    private static readonly TimeSpan Step = TimeSpan.FromSeconds(15), Longest = TimeSpan.FromMinutes(20);

    // The state of a start that nobody watched says nothing.
    public void Closed()
    {
        var s = store.Read();
        if (s.Boot is not null) store.Write(s with { Boot = null, Fails = 0, Crashes = 0 });
    }

    // Returns why it acted, or null.
    public async Task<string?> RunAsync()
    {
        var first = system.IsFirstRun();
        var s = store.Read();
        var adapter = system.Adapter();
        var version = VersionOf(adapter);
        LastEnd? crash = null;
        if (first)
        {
            var end = system.LastEnd();
            if (end is { Unclean: true, Code: not 0 }) crash = end;
            s = GuardLogic.NewBoot(s, version, end.Unclean, system.NewestRecord());
            if (crash is not null && GuardLogic.IsGraphicsCrash(crash.Code)) (s, crash) = (GuardLogic.Crash(s, true), null);
            system.Log($"start: driver {version ?? "none"}, the last end was {(end.Unclean ? "not clean" : "clean")}, crash {end.Code:x}, good {s.Good ?? "none"}, fails {s.Fails}, crashes {s.Crashes}");
            store.Write(s);
        }
        else if (s.Boot is null)
        {
            // It was opened or installed while Windows ran.
            store.Write(s = s with { Boot = new GuardBoot(version, false, false), Since = system.NewestRecord() });
        }
        else if (version is null || s.Good == version || s.Acted == version) return null;

        var began = system.Clock;
        int? dwm = null;
        var since = began;
        while (true)
        {
            // Somebody may have turned it off or on in the window meanwhile.
            s = store.Read();
            adapter = system.Adapter();
            if (s.Boot is null || adapter is { IsOff: true }) return null;
            version = VersionOf(adapter);
            // Plug and Play has just put a new driver in.
            if (s.Boot.Version != version) store.Write(s = s with { Boot = s.Boot with { Version = version } });
            if (crash is not null && system.DumpNamesGraphics(crash) is bool named)
            {
                store.Write(s = GuardLogic.Crash(s, named));
                system.Log($"the dump of crash {crash.Code:x} {(named ? "names" : "does not name")} the graphics driver");
                crash = null;
            }
            if (GuardLogic.Decide(s, version, system.DwmEnds(s.Since)) is string reason)
                return await ActAsync(s, adapter!, version!, reason).ConfigureAwait(false);

            var now = system.DwmProcess();
            if (now != dwm) (dwm, since) = (now, system.Clock);
            if (dwm is not null && system.Clock - since >= GuardLogic.Stable)
            {
                // A crash without a dump until now was not the graphics driver's.
                if (crash is not null) s = GuardLogic.Crash(s, false);
                store.Write(s with { Boot = s.Boot! with { Reached = true, Setup = system.IsSetup() } });
                return null;
            }
            if (system.Clock - began >= Longest) return null;
            await system.WaitAsync(Step).ConfigureAwait(false);
        }
    }

    private static string? VersionOf(DriverDevice? adapter) => adapter is { IsOff: false, Inf: not null } ? adapter.Version : null;

    private async Task<string?> ActAsync(GuardState s, DriverDevice adapter, string version, string reason)
    {
        system.Log($"the graphics driver {version} does not work ({reason}): turning {adapter.Id} off");
        if (!system.TurnOff(adapter))
        {
            system.Log("that failed, so there is no restart");
            return null;
        }
        // Written before the restart: whatever comes next, it does not act twice.
        store.Write(GuardLogic.Act(s, version, reason, system.Now));
        for (var began = system.Clock; !system.MayRestart(); await system.WaitAsync(Step).ConfigureAwait(false))
        {
            if (system.Clock - began < Longest) continue;
            system.Log("no restart: the first setup of Windows does it itself. The adapter is off after that");
            return reason;
        }
        system.Restart();
        return reason;
    }
}
