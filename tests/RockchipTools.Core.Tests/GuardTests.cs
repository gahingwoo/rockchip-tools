// SPDX-License-Identifier: GPL-2.0-only
using RockchipTools.Core.Devices;

namespace RockchipTools.Core.Tests;

public sealed class GuardTests : IDisposable
{
    private const string V1 = "1.0.0.20", V2 = "1.0.0.99";

    // A Windows that can be started again and again.
    private sealed class FakeWindows(DeviceRig rig) : IGuardSystem
    {
        private bool _first;
        private long _record = 100;
        private readonly List<DwmEnd> _ends = [];

        public LastEnd End { get; set; } = new(false, 0, 0);
        public bool? Dump { get; set; }
        public bool Setup { get; set; }
        public Func<TimeSpan, bool> Restartable { get; set; } = _ => true;
        // dwm.exe ends that often, one every so many seconds.
        public (int Times, double Every) Crashing { get; set; }
        public bool HasDwm { get; set; } = true;
        public Action<TimeSpan>? OnStep { get; set; }
        public int Restarts { get; private set; }
        public int Steps { get; private set; }
        public List<string> Lines { get; } = [];

        // The restart: what was marked is now so.
        public void Boot(bool clean = true, uint code = 0)
        {
            _first = true;
            End = new LastEnd(!clean, code, 1);
            Clock = TimeSpan.Zero;
            Steps = 0;
            Crashing = default;
            _made = 0;
            var off = (rig.Flags(DeviceRig.Gpu) & 1) != 0;
            rig.Nodes.All[DeviceRig.Gpu] = off ? new DeviceNode(false, 22) : new DeviceNode(true, 0);
        }

        public bool IsFirstRun() { var f = _first; _first = false; return f; }
        public LastEnd LastEnd() => End;
        public DriverDevice? Adapter() => rig.List().FirstOrDefault(d => d.IsGraphics);
        public long NewestRecord() => _record;
        public IReadOnlyList<DwmEnd> DwmEnds(long since)
        {
            var due = Crashing.Every > 0 ? Math.Min(Crashing.Times, (int)(Clock.TotalSeconds / Crashing.Every)) : 0;
            while (_made < due) _ends.Add(new DwmEnd(++_record, DateTime.UnixEpoch + TimeSpan.FromSeconds(++_made * Crashing.Every), "dwminit"));
            return _ends.Where(e => e.Record > since).ToList();
        }
        private int _made;
        public int? DwmProcess() => HasDwm ? 1000 + _made : null;
        public bool IsSetup() => Setup;
        public bool MayRestart() => Restartable(Clock);
        public bool? DumpNamesGraphics(LastEnd end) => Dump;
        public bool TurnOff(DriverDevice a) => rig.Changer.Apply(DeviceChanger.Off, [a.Id]);
        public void Restart() => Restarts++;
        public TimeSpan Clock { get; private set; }
        public DateTimeOffset Now => rig.Rig.Now;
        public Task WaitAsync(TimeSpan time) { Clock += time; Steps++; OnStep?.Invoke(Clock); return Task.CompletedTask; }
        public void Log(string text) => Lines.Add(text);
    }

    private readonly DeviceRig _rig = new();
    private readonly FakeWindows _windows;

    public GuardTests() => _windows = new FakeWindows(_rig);

    private Task<string?> RunAsync() => new GraphicsGuard(_windows, _rig.Guard).RunAsync();
    private GuardState State => _rig.Guard.Read();
    private bool IsOff => _rig.Flags(DeviceRig.Gpu) == 1;

    private void Update(string version) => _rig.Rig.Registry.SetString($@"{UpdateClass}\0020", "DriverVersion", version);
    private const string UpdateClass = Core.Update.InstalledDrivers.Classes + @"\{c}";

    [Fact]
    public async Task AGoodStartEndsTheWatchAndAGoodEndProvesTheDriver()
    {
        _windows.Boot();
        Assert.Null(await RunAsync());
        Assert.Equal(new GuardBoot(V1, true, false), State.Boot);
        Assert.Null(State.Good);
        // Two minutes, and nothing more.
        Assert.Equal(TimeSpan.FromMinutes(2), _windows.Clock);
        _windows.Boot();
        await RunAsync();
        Assert.Equal(V1, State.Good);
        // From now on it does nothing with this version.
        _windows.Boot();
        _windows.Crashing = (100, 5);
        Assert.Null(await RunAsync());
        foreach (var _ in Enumerable.Range(0, 4)) { _windows.Boot(clean: false, code: 0x116); await RunAsync(); }
        Assert.False(IsOff);
        Assert.Equal(0, _windows.Restarts);
    }

    [Fact]
    public async Task ADesktopThatEndsAgainAndAgainTurnsTheAdapterOff()
    {
        _windows.Boot();
        _windows.Setup = true;
        _windows.Crashing = (100, 8);
        Assert.Equal("dwm", await RunAsync());
        Assert.True(IsOff);
        Assert.Equal(1, _windows.Restarts);
        Assert.True(_windows.Clock < TimeSpan.FromMinutes(1));
        Assert.Equal(new GraphicsOff("guard", "dwm", V1, _rig.Rig.Now), State.Off);
        // After the restart there is nothing to watch, and no second restart.
        _windows.Boot();
        _windows.Crashing = (100, 8);
        Assert.Null(await RunAsync());
        Assert.Null(await RunAsync());
        Assert.Equal(1, _windows.Restarts);
        Assert.Equal("guard", _rig.Service().Get().GraphicsOff?.By);
    }

    [Theory]
    [InlineData(4, 5)]
    [InlineData(20, 50)]
    public async Task AFewEndsAreNoReason(int times, double every)
    {
        _windows.Boot();
        _windows.Crashing = (times, every);
        Assert.Null(await RunAsync());
        Assert.False(IsOff);
    }

    [Fact]
    public async Task EndsOfTheStartBeforeDoNotCount()
    {
        _windows.Boot();
        _windows.Crashing = (4, 5);
        await RunAsync();
        _windows.Boot();
        _windows.Crashing = (4, 5);
        Assert.Null(await RunAsync());
    }

    // Off by hand in Device Manager, on by hand there: the guard has had its turn.
    [Fact]
    public async Task ItActsOnceForAVersionUntilItIsTurnedOnHere()
    {
        _windows.Boot();
        _windows.Crashing = (100, 5);
        await RunAsync();
        _rig.Rig.Registry.WriteDword($@"{RegistryPaths.Enum}\{DeviceRig.Gpu}", "ConfigFlags", 0);
        foreach (var _ in Enumerable.Range(0, 4))
        {
            _windows.Boot(clean: false, code: 0x119);
            _windows.Crashing = (200, 5);
            Assert.Null(await RunAsync());
        }
        Assert.Equal(1, _windows.Restarts);
        Assert.False(IsOff);
        // Turned on on the page: watched again.
        Assert.Null(await _rig.Changer.ChangeAsync(DeviceChanger.On, [DeviceRig.Gpu]));
        _windows.Boot();
        _windows.Crashing = (300, 5);
        Assert.Equal("dwm", await RunAsync());
        Assert.Equal(2, _windows.Restarts);
    }

    [Fact]
    public async Task AnotherVersionIsWatchedAnew()
    {
        _windows.Boot(); await RunAsync(); _windows.Boot(); await RunAsync();
        Assert.Equal(V1, State.Good);
        Update(V2);
        _windows.Boot();
        _windows.Crashing = (100, 5);
        Assert.Equal("dwm", await RunAsync());
        Assert.Equal(V2, State.Acted);
    }

    // Plug and Play puts the new driver in while the guard already runs.
    [Fact]
    public async Task ADriverThatComesDuringTheStartCounts()
    {
        _windows.Boot(); await RunAsync(); _windows.Boot(); await RunAsync();
        _windows.Boot();
        _windows.OnStep = t => { if (t == TimeSpan.FromSeconds(30)) { Update(V2); _windows.Crashing = (100, 1); } };
        Assert.Equal("dwm", await RunAsync());
        Assert.Equal(V2, State.Acted);
    }

    private async Task DieAsync()
    {
        _windows.OnStep = t => { if (t >= TimeSpan.FromSeconds(45)) throw new OperationCanceledException(); };
        await Assert.ThrowsAsync<OperationCanceledException>(RunAsync);
        _windows.OnStep = null;
    }

    [Fact]
    public async Task TwoStartsWithoutADesktopTurnTheAdapterOff()
    {
        _windows.Boot();
        await DieAsync();
        _windows.Boot(clean: false);
        await DieAsync();
        Assert.False(IsOff);
        _windows.Boot(clean: false);
        Assert.Equal("boots", await RunAsync());
        Assert.Equal((true, 1, 0), (IsOff, _windows.Restarts, _windows.Steps));
    }

    [Fact]
    public async Task QuickRestartsOfAUserAreNoFailures()
    {
        foreach (var _ in Enumerable.Range(0, 5)) { _windows.Boot(); await DieAsync(); }
        Assert.False(IsOff);
        // One bad, one good, one bad.
        _windows.Boot(clean: false); await DieAsync();
        _windows.Boot(); await RunAsync();
        _windows.Boot(clean: false); await RunAsync();
        Assert.False(IsOff);
        Assert.Equal(0, State.Fails);
    }

    [Theory]
    [InlineData(0x116u, null, true)]
    [InlineData(0xD1u, true, true)]
    [InlineData(0xD1u, false, false)]
    [InlineData(0x133u, null, false)]
    public async Task TwoCrashesInARowByTheDriverTurnItOff(uint code, bool? dump, bool off)
    {
        _windows.Boot();
        await RunAsync();
        _windows.Dump = dump;
        _windows.Boot(clean: false, code: code);
        Assert.Null(await RunAsync());
        _windows.Boot(clean: false, code: code);
        Assert.Equal(off ? "bugcheck" : null, await RunAsync());
        Assert.Equal(off, IsOff);
    }

    [Fact]
    public async Task ACrashOfSomethingElseInBetweenBeginsAnew()
    {
        _windows.Boot(); await RunAsync();
        _windows.Dump = false;
        foreach (var code in new uint[] { 0x116, 0xD1, 0x116 })
        {
            _windows.Boot(clean: false, code: code);
            Assert.Null(await RunAsync());
        }
        Assert.Equal(1, State.Crashes);
    }

    [Fact]
    public async Task WhatTheUserTurnedOffIsLeftAlone()
    {
        await _rig.Changer.ChangeAsync(DeviceChanger.Off, [DeviceRig.Gpu]);
        foreach (var _ in Enumerable.Range(0, 3))
        {
            _windows.Boot(clean: false, code: 0x116);
            _windows.Crashing = (100, 5);
            Assert.Null(await RunAsync());
        }
        Assert.Equal(0, _windows.Restarts);
        Assert.Equal("user", State.Off?.By);
    }

    // The user is faster than the guard's two minutes.
    [Fact]
    public async Task AChangeDuringTheWatchIsKept()
    {
        _windows.Boot();
        _windows.OnStep = t => { if (t == TimeSpan.FromSeconds(60)) _rig.Changer.ChangeAsync(DeviceChanger.Off, [DeviceRig.Gpu]).Wait(); };
        Assert.Null(await RunAsync());
        Assert.Equal("user", State.Off?.By);
        Assert.Null(State.Boot);
    }

    [Fact]
    public async Task AStartDuringSetupProvesNothing()
    {
        _windows.Setup = true;
        _windows.Boot(); await RunAsync();
        _windows.Boot(); await RunAsync();
        Assert.Null(State.Good);
        _windows.Setup = false;
        _windows.Boot(); await RunAsync();
        _windows.Boot(); await RunAsync();
        Assert.Equal(V1, State.Good);
    }

    [Fact]
    public async Task SetupIsNotInterrupted()
    {
        _windows.Boot();
        _windows.Restartable = t => t > TimeSpan.FromMinutes(5);
        _windows.Crashing = (100, 5);
        Assert.Equal("dwm", await RunAsync());
        Assert.Equal(1, _windows.Restarts);
        Assert.True(_windows.Clock > TimeSpan.FromMinutes(5));
    }

    [Fact]
    public async Task SetupThatRestartsByItselfIsWaitedForAndLeft()
    {
        _windows.Boot();
        _windows.Restartable = _ => false;
        _windows.Crashing = (100, 5);
        Assert.Equal("dwm", await RunAsync());
        Assert.Equal((0, true), (_windows.Restarts, IsOff));
        Assert.True(_windows.Clock < TimeSpan.FromMinutes(25));
    }

    [Fact]
    public async Task TheWatchEndsAlsoWithoutADesktop()
    {
        _windows.Boot();
        _windows.HasDwm = false;
        Assert.Null(await RunAsync());
        Assert.Equal(TimeSpan.FromMinutes(20), _windows.Clock);
    }

    [Fact]
    public async Task AStartWithTheGuardClosedSaysNothing()
    {
        _windows.Boot(); await DieAsync();
        new GraphicsGuard(_windows, _rig.Guard).Closed();
        Assert.Null(State.Boot);
        _windows.Boot(clean: false); await DieAsync();
        Assert.Equal(0, State.Fails);
    }

    [Fact]
    public void ADamagedFileIsAnEmptyOne()
    {
        Directory.CreateDirectory(_rig.Rig.Layout.State);
        File.WriteAllBytes(_rig.Guard.File, new byte[200]);
        Assert.Equal(new GuardState(), State);
        File.WriteAllText(_rig.Guard.File, """{"fails":"x","off":7,"boot":{"reached":1}}""");
        Assert.Equal(new GuardState { Boot = new GuardBoot(null, false, false) }, State);
    }

    // ---- events -----------------------------------------------------------------

    private static EventEntry Event(string provider, string id, long record, string time, params (string, string)[] data) =>
        new(time, provider, id, "error", data) { Record = record };

    [Fact]
    public void EndsOfDwmAreToldFromOthers()
    {
        const string t = "2026-12-29 10:00:00.000";
        static string Text(string code, string gpu = "Mali-G52") =>
            $"The Desktop Window Manager process has exited. (Process exit code: {code}, Restart count: 1, Primary display device ID: {gpu})";
        Assert.Equal("dwminit", GuardEvents.Dwm(Event("Dwminit", "0", 1, t, ("Data", Text("0xc00001ad"))))?.Source);
        Assert.Equal("error", GuardEvents.Dwm(Event("Application Error", "1000", 1, t, ("AppName", "dwm.exe"), ("x", "10.0")))?.Source);
        Assert.Null(GuardEvents.Dwm(Event("Application Error", "1000", 1, t, ("AppName", "chrome.exe"))));
        foreach (var normal in new[] { "0x40010004", "0xd00002fe", "0x00000000" })
            Assert.Null(GuardEvents.Dwm(Event("Dwminit", "0", 1, t, ("Data", Text(normal)))));
        Assert.Null(GuardEvents.Dwm(Event("Dwminit", "0", 1, t, ("Data", Text("0xc00001ad", "Microsoft Remote Display Adapter")))));
    }

    // One end gives an event of each kind: three of both are three ends.
    [Fact]
    public void TwoEventsOfOneEndAreOneEnd()
    {
        DwmEnd[] Both(int n) => Enumerable.Range(0, n).SelectMany(i => new[] { "error", "dwminit" }.Select((s, k) =>
            new DwmEnd((i * 2) + k, DateTime.UnixEpoch.AddSeconds(i * 10), s))).ToArray();
        Assert.False(GuardLogic.IsBurst(Both(4)));
        Assert.True(GuardLogic.IsBurst(Both(5)));
        Assert.False(GuardLogic.IsBurst([]));
    }

    [Fact]
    public void TheLastEndIsReadFromThisStartOnly()
    {
        EventEntry Start(long r, string t) => Event("Microsoft-Windows-Kernel-General", "12", r, t);
        EventEntry Dirty(long r, string t) => Event("Microsoft-Windows-Kernel-Power", "41", r, t, ("BugcheckCode", "278"), ("BugcheckParameter1", "0xffffe38e725bf6b8"));
        var bad = new LastEnd(true, 0x116, 0xffffe38e725bf6b8);
        Assert.Equal(bad, GuardEvents.End([Dirty(12, "2026-12-29 10:00:05.000"), Start(10, "2026-12-29 10:00:00.000")]));
        // In another order, a few records apart.
        Assert.Equal(bad, GuardEvents.End([Start(12, "2026-12-29 10:00:00.000"), Dirty(10, "2026-12-29 10:00:05.000")]));
        Assert.False(GuardEvents.End([Start(500, "2026-12-29 11:00:00.000"), Dirty(12, "2026-12-29 10:00:05.000"), Start(10, "2026-12-29 10:00:00.000")]).Unclean);
        Assert.False(GuardEvents.End([]).Unclean);
    }

    public void Dispose() => _rig.Dispose();
}
