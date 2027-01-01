// SPDX-License-Identifier: GPL-2.0-only
using RockchipTools.Core.Devices;
using RockchipTools.Core.Update;
using RockchipTools.Core.ViewModels;

namespace RockchipTools.Core.Tests;

public sealed class HardwareTests : IDisposable
{
    private const string Gpu = @"ACPI\RKCP7410\0";
    private const string Parameters = RegistryPaths.Enum + @"\" + Gpu + @"\Device Parameters";
    private readonly Rig _rig = Board("JLCLab (LCKFB) TaishanPi 4M");
    private readonly DisplayTrial _trial;
    private readonly HardwareSettings _settings;
    private readonly HardwareChanger _changer;

    public HardwareTests()
    {
        _trial = new DisplayTrial(_rig.Layout);
        _settings = new HardwareSettings(_rig.HelperMachine, _trial);
        _changer = new HardwareChanger(_settings, _trial, _rig.Runner, Path.Combine(_rig.Root, "Windows"), @"C:\x\rktool-helper.exe", _ => { });
        _rig.Hardware = _changer;
    }

    private static Rig Board(string product, string gpu = Gpu, bool driver = true)
    {
        var rig = new Rig(product, "v1.1");
        if (driver)
        {
            rig.Registry.SetString(RegistryPaths.Enum + @"\" + gpu, "Service", "maliwddm");
            rig.Registry.SetString(RegistryPaths.Services + @"\maliwddm\Enum", "0", gpu);
        }
        return rig;
    }

    private static HardwareSetting One(HardwareSettings s, string id) => s.Read().Single(x => x.Id == id);
    private uint? Value(string name) => _rig.Registry.ReadDword(Parameters, name);
    private static Dictionary<string, long?> Set(params (string Id, long? Value)[] v) => v.ToDictionary(x => x.Id, x => x.Value);

    [Fact]
    public void OnlyWhatFitsTheChipAndTheDriver()
    {
        Assert.Equal(13, _settings.Read().Count);
        Assert.Equal(new[] { "display", "video", "graphics" }, _settings.Read().Select(s => s.Group).Distinct());
        using var tspi3m = Board("JLCLab (LCKFB) TaishanPi 3M", @"ACPI\RKCP7402\0");
        var of3576 = new HardwareSettings(tspi3m.Machine).Read().Select(s => s.Id).ToList();
        Assert.Contains("gpu.ddc_ci", of3576);
        Assert.DoesNotContain("gpu.vulkan", of3576);
        using var bare = Board("JLCLab (LCKFB) TaishanPi 4M", driver: false);
        Assert.Empty(new HardwareSettings(bare.Machine).Read());
        using var pc = Board("Some laptop", @"ACPI\OTHER\0");
        Assert.Empty(new HardwareSettings(pc.Machine).Read());
    }

    // Four displays at once: the driver does not read five of them.
    [Fact]
    public async Task WhatTheDriverDoesNotReadIsNotThere()
    {
        _rig.Registry.SetDword(Parameters + @"\maliwddm", "D4_Setting", 1);
        Assert.Equal(new[] { "gpu.usbc_dp", "gpu.hdmi_10bit", "gpu.ddc_ci", "gpu.video_decode", "gpu.video_av1", "gpu.video_10bit", "gpu.video_processor", "gpu.vulkan" },
            _settings.Read().Select(s => s.Id));
        Assert.Equal("not_allowed", await _changer.ApplyAsync(Set(("gpu.hw_cursor", 1))));
        _rig.Registry.SetDword(Parameters + @"\maliwddm", "D4_Setting", 0);
        Assert.Equal(13, _settings.Read().Count);
    }

    [Fact]
    public void WhatTheDriverSaysIsInForce()
    {
        _rig.Registry.SetDword(Parameters, "G610Vulkan", 1);
        _rig.Registry.SetDword(Parameters + @"\maliwddm", "G610Vulkan", 0);
        _rig.Registry.SetDword(Parameters + @"\maliwddm", "Dp_Setting", 3);
        _rig.Registry.SetDword(Parameters + @"\maliwddm", "Vx_Cursor", 77);
        var v = One(_settings, "gpu.vulkan");
        Assert.Equal((1L, 1L, 0L), (v.Stored, v.Default, v.InForce));
        // The driver chose by the board: there is no default to name.
        var dp = One(_settings, "gpu.usbc_dp");
        Assert.Equal((null, null, 2L), (dp.Stored, dp.Default, dp.InForce));
        // A number nobody knows, and one that is not there, say nothing.
        Assert.Null(One(_settings, "gpu.hw_cursor").InForce);
        Assert.Null(One(_settings, "gpu.video_decode").InForce);
    }

    [Fact]
    public async Task TheHelperWritesAllOrNothing()
    {
        await using var client = new HelperClient(await _rig.Helper.StartAsync(default));
        Assert.Null(await client.SettingsAsync(Set(("gpu.vulkan", 1), ("gpu.video_decode", 0))));
        Assert.Equal((1u, 0u), (Value("G610Vulkan"), Value("UmdVideo")));
        // No display setting, so nothing is watched.
        Assert.Null(_trial.Read());
        Assert.Empty(_rig.Runner.Calls);
        foreach (var bad in new[] { ("gpu.video_decode", 1L), ("gpu.vulkan", 7L), ("gpu.nothing", 1L), ("gpu.vulkan", long.MinValue) })
            Assert.Equal("not_allowed", await client.SettingsAsync(Set(("gpu.video_av1", 0), bad)));
        Assert.Equal("not_allowed", await client.SettingsAsync(Set()));
        Assert.Null(Value("UmdVideoAv1"));
        Assert.Null(await client.SettingsAsync(Set(("gpu.vulkan", null))));
        Assert.Null(Value("G610Vulkan"));
    }

    [Fact]
    public async Task ADisplaySettingIsWatchedOrNotChanged()
    {
        _rig.Registry.SetDword(Parameters, "DdcCi", 1);
        Assert.Null(await _changer.ApplyAsync(Set(("gpu.ddc_ci", 0), ("gpu.hw_cursor", 1), ("gpu.vulkan", 1))));
        Assert.Contains("/sc onstart", Assert.Single(_rig.Runner.Calls));
        Assert.Contains("rktool-helper.exe\\\" settings trial", _rig.Runner.Calls[0]);
        var t = _trial.Read()!;
        Assert.Equal((0, 2), (t.Starts, t.Before.Count));
        Assert.Equal((1L, (long?)null), (t.Before["gpu.ddc_ci"], t.Before["gpu.hw_cursor"]));
        // Changed again before the restart: the way back is to what was first.
        Assert.Null(await _changer.ApplyAsync(Set(("gpu.ddc_ci", null), ("gpu.vop_gamma", 1))));
        Assert.Equal((1L, 3), (_trial.Read()!.Before["gpu.ddc_ci"], _trial.Read()!.Before.Count));
        // No task, no change.
        _trial.End();
        _rig.Runner.OnRun = (_, _, _) => 1;
        Assert.Equal("change_failed", await _changer.ApplyAsync(Set(("gpu.hw_cursor", 0))));
        Assert.Equal(1u, Value("HwCursor"));
        Assert.Null(_trial.Read());
    }

    [Fact]
    public async Task AChangeThatFailsHalfwayGoesBackAsAWhole()
    {
        _rig.Registry.SetDword(Parameters, "DdcCi", 1);
        _rig.Registry.DenyValue = "HwCursor";
        Assert.Equal("change_failed", await _changer.ApplyAsync(Set(("gpu.vulkan", 1), ("gpu.ddc_ci", 0), ("gpu.hw_cursor", 1))));
        Assert.Equal((null, 1u, null), (Value("G610Vulkan"), Value("DdcCi"), Value("HwCursor")));
        // Nothing changed, so there is nothing to ask about after a restart.
        Assert.Null(_trial.Read());
        Assert.Empty(_rig.Runner.Calls);
        _rig.Registry.DenyValue = null;
        // Without the task the other settings of the same change go back too,
        // and an earlier change that is watched stays as it was.
        Assert.Null(await _changer.ApplyAsync(Set(("gpu.ddc_ci", 0))));
        var first = _trial.Read()!;
        _rig.Runner.OnRun = (_, _, _) => 1;
        Assert.Equal("change_failed", await _changer.ApplyAsync(Set(("gpu.vulkan", 1), ("gpu.hw_cursor", 1))));
        Assert.Equal((null, 0u, null), (Value("G610Vulkan"), Value("DdcCi"), Value("HwCursor")));
        Assert.Equal((first.Id, 1), (_trial.Read()!.Id, _trial.Read()!.Before.Count));
    }

    private sealed class FakeSystem : ITrialSystem
    {
        public Func<TimeSpan, uint> Says { get; init; } = _ => 0;
        public TimeSpan SignIn { get; init; } = TimeSpan.FromSeconds(20);
        public int Restarts { get; private set; }
        public List<double> Opened { get; } = [];
        public void OpenWindow() => Opened.Add(Clock.TotalSeconds);
        public uint Answer(uint trial) => Says(Clock);
        public bool IsSignedIn() => Clock >= SignIn;
        public TimeSpan Clock { get; private set; }
        public Task WaitAsync(TimeSpan time) { Clock += time; return Task.CompletedTask; }
        public void Restart() => Restarts++;
        public void Log(string text) { }
    }

    private async Task<(string? Result, FakeSystem System)> WatchAsync(FakeSystem s)
    {
        await _changer.ApplyAsync(Set(("gpu.hw_cursor", 1)));
        return (await new DisplayTrialWatch(s, _trial, new HardwareSettings(_rig.HelperMachine)).RunAsync(), s);
    }

    [Fact]
    public async Task KeptIsKept()
    {
        var (r, s) = await WatchAsync(new() { Says = t => t.TotalSeconds > 60 ? TrialAnswer.Keep : t.TotalSeconds > 45 ? TrialAnswer.Asked : 0u });
        Assert.Equal(("kept", 0, 1u), (r, s.Restarts, Value("HwCursor")));
        // Once, soon after the sign-in.
        Assert.Equal(25, Assert.Single(s.Opened));
        Assert.Null(_trial.Read());
        Assert.False(_trial.WasTakenBack);
        Assert.Null(await new DisplayTrialWatch(s, _trial, _settings).RunAsync());
    }

    [Theory]
    [InlineData("nobody answers", 45, 0, 84)]
    [InlineData("the user says no", 45, 50, 50)]
    [InlineData("no window at all", 9999, 0, 202)]
    public async Task ElseItGoesBackAndRestartsOnce(string what, int asked, int no, int until)
    {
        var (r, s) = await WatchAsync(new() { Says = t => no > 0 && t.TotalSeconds >= no ? TrialAnswer.GoBack : t.TotalSeconds >= asked ? TrialAnswer.Asked : 0u });
        Assert.True(r == "back" && s.Restarts == 1, what);
        Assert.InRange(s.Clock.TotalSeconds, until - 2, until + 2);
        Assert.Null(Value("HwCursor"));
        Assert.True(_trial.WasTakenBack);
        Assert.Null(await new DisplayTrialWatch(s, _trial, _settings).RunAsync());
        Assert.Equal(1, s.Restarts);
    }

    // No picture: the user switches the board off and on.
    [Fact]
    public async Task ASecondStartGoesBackAtOnce()
    {
        await _changer.ApplyAsync(Set(("gpu.hw_cursor", 1)));
        _trial.Write(_trial.Read()! with { Starts = 1 });
        var s = new FakeSystem();
        Assert.Equal("back", await new DisplayTrialWatch(s, _trial, _settings).RunAsync());
        Assert.Equal((1, TimeSpan.Zero), (s.Restarts, s.Clock));
        Assert.Empty(s.Opened);
    }

    // The user was faster.
    [Fact]
    public async Task AWindowThatAsksIsNotOpenedAgain()
    {
        var (r, s) = await WatchAsync(new() { Says = t => t.TotalSeconds > 30 ? TrialAnswer.Keep : t.TotalSeconds > 22 ? TrialAnswer.Asked : 0u });
        Assert.Equal("kept", r);
        Assert.Empty(s.Opened);
    }

    [Fact]
    public void AnAnswerCountsForItsTrialOnly()
    {
        var user = new Testing.FakeRegistry();
        TrialAnswer.Say(user, 5, TrialAnswer.Asked);
        Assert.Equal((5u, 1u), (user.ReadDword(TrialAnswer.Key, "Trial"), user.ReadDword(TrialAnswer.Key, "Answer")));
        var users = new Testing.FakeRegistry();
        users.SetDword(@"S-1-5-21-1\" + TrialAnswer.Key, "Trial", 5);
        users.SetDword(@"S-1-5-21-1\" + TrialAnswer.Key, "Answer", TrialAnswer.Keep);
        users.SetString(@"S-1-5-18\Software", "x", "y");
        Assert.Equal((TrialAnswer.Keep, 0u), (TrialAnswer.Of(users, 5), TrialAnswer.Of(users, 6)));
    }

    // ---- the page and the control file --------------------------------------

    private sealed class Texts : IUpdateTexts { public string Get(string key) => key is "IsDefault" or "DefaultIs" or "InForce" ? key + " {0}" : key; }

    private static RemoteControl Control(string json) => RemoteControl.Parse(System.Text.Encoding.UTF8.GetBytes(json), "0.1.2")!;

    [Fact]
    public void EverySettingIsClosedUntilItIsOpenedForAllOrForABoard()
    {
        Assert.Equal(13, RemoteControl.Settings.Length);
        Assert.False(HardwareViewModel.MayShow(RemoteControl.Empty));
        var c = Control("""{"schema":1,"open":[{"function":"gpu.vulkan"}],"boards":{"tspi4m":{"open":[{"function":"gpu.ddc_ci"}],"closed":[{"function":"gpu.vulkan","reason":{"en":"x","zh-Hans":"x"}}]}}}""");
        Assert.True(c.For("rk3588").IsOpen("gpu.vulkan"));
        Assert.False(c.For("rk3588").IsOpen("gpu.ddc_ci"));
        Assert.True(c.For("tspi4m").IsOpen("gpu.ddc_ci"));
        Assert.False(c.For("tspi4m").IsOpen("gpu.vulkan"));
        // One on this computer, through the registry.
        var here = new Testing.FakeRegistry();
        here.SetDword(LocalFeatures.Key, "gpu.hw_cursor", 1);
        Assert.True(RemoteControl.Empty.With(LocalFeatures.Read(here)).IsOpen("gpu.hw_cursor"));
    }

    [Fact]
    public async Task ThePageSavesAllChangesAtOnce()
    {
        var backend = new FakeBackend { Control = Control("""{"schema":1,"open":[{"function":"gpu.vulkan"},{"function":"gpu.usbc_dp"},{"function":"gpu.video_decode"}]}""") };
        var page = new HardwareViewModel(backend, new Texts(), new Texts(), "en");
        await page.LoadAsync();
        Assert.Equal(new[] { "Group_display", "Group_video", "Group_graphics" }, page.Groups.Select(g => g.Name));
        HardwareRow Row(string id) => page.Groups.SelectMany(g => g.Rows).Single(r => r.Id == id);
        Assert.Equal((false, false, false), (page.CanSave, page.CanReset, page.NeedsRestart));
        Assert.Equal((true, true, "DefaultIs On InForce On", true), (Row("gpu.vulkan").IsSwitch, Row("gpu.vulkan").IsOn, Row("gpu.vulkan").State, Row("gpu.vulkan").HasRuntimeLink));
        Assert.Equal(("On", "Off"), (Row("gpu.vulkan").OnText, Row("gpu.vulkan").OffText));
        var chinese = new HardwareViewModel(backend, new Texts(), new Texts(), "zh-Hans");
        await chinese.LoadAsync();
        Assert.Equal("开", chinese.Groups.SelectMany(g => g.Rows).Single(r => r.Id == "gpu.vulkan").OnText);
        Assert.Equal(new[] { "DriverDecides", "Off", "On", "On, with hot plug" }, Row("gpu.usbc_dp").Options);
        Assert.Equal(new[] { "Off", "IsDefault On" }, Row("gpu.video_decode").Options);
        Row("gpu.vulkan").IsOn = false;
        Row("gpu.usbc_dp").Selected = 1;
        Assert.True(page.CanSave);
        // Opened again before it is saved: the choice is still there.
        await page.LoadAsync();
        Assert.False(Row("gpu.vulkan").IsOn);
        backend.HardwareError = "rights_refused";
        await page.SaveAsync();
        Assert.Equal(("Error_rights_refused", false, true), (page.Result, page.NeedsRestart, page.CanSave));
        backend.HardwareError = null;
        await page.SaveAsync();
        Assert.Contains("hardware gpu.usbc_dp=0 gpu.vulkan=0", backend.Calls);
        Assert.Equal((true, false, true), (page.NeedsRestart, page.CanSave, page.CanReset));
        Assert.True(!Row("gpu.vulkan").IsOn && Row("gpu.vulkan").WaitsForRestart);
        await page.ResetAsync();
        Assert.Contains("hardware gpu.usbc_dp=default gpu.vulkan=default", backend.Calls);
        Assert.True(Row("gpu.vulkan").IsOn);
        // Closed: not there, and nothing is written.
        backend.Control = RemoteControl.Empty;
        await page.LoadAsync();
        Assert.True(page.IsEmpty);
    }

    [Fact]
    public async Task TheNpuIsShownWhereItIsOpen()
    {
        var backend = new FakeBackend { Control = Control("""{"schema":1,"open":[{"function":"hardware-npu"}]}""") };
        Assert.True(HardwareViewModel.MayShow(backend.Control));
        var page = new HardwareViewModel(backend, new Texts(), new Texts(), "en");
        await page.LoadAsync();
        Assert.Equal((false, true, "State_Works", "NpuCores NpuDriver"), (page.IsEmpty, page.HasNpu, page.NpuState, page.NpuDetails));
        backend.Control = RemoteControl.Empty;
        await page.LoadAsync();
        Assert.Equal((true, false, ""), (page.IsEmpty, page.HasNpu, page.NpuState));
    }

    [Fact]
    public void TheNpuIsTheDeviceOfItsDriver()
    {
        const string id = @"ACPI\RKCP3588\0", driver = @"{f01a9d53-3ff6-48d2-9f97-c8a7004be10c}\0000";
        var nodes = new FakeNodes();
        Assert.Null(NpuInfo.Of(_rig.Machine, nodes));
        _rig.Registry.SetString(RegistryPaths.Services + @"\rknpumcdm\Enum", "0", id);
        _rig.Registry.SetString(RegistryPaths.Enum + @"\" + id, "Driver", driver);
        _rig.Registry.SetString(InstalledDrivers.Classes + @"\" + driver, "DriverVersion", "8.12.15.369");
        // In the registry, but not there.
        Assert.Null(NpuInfo.Of(_rig.Machine, nodes));
        nodes.All[id] = new DeviceNode(true, 0);
        Assert.Equal(new NpuInfo(DeviceState.Works, 0, "8.12.15.369", 3), NpuInfo.Of(_rig.Machine, nodes));
        nodes.All[id] = new DeviceNode(false, 10);
        Assert.Equal((DeviceState.Error, 10u), (NpuInfo.Of(_rig.Machine, nodes)!.State, NpuInfo.Of(_rig.Machine, nodes)!.Problem));
    }

    public void Dispose() => _rig.Dispose();
}
