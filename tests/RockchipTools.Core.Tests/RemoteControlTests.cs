// SPDX-License-Identifier: GPL-2.0-only
using System.Text;
using RockchipTools.Core.Update;
using RockchipTools.Core.ViewModels;

namespace RockchipTools.Core.Tests;

public sealed class RemoteControlTests : IDisposable
{
    private const string Reason = """ "reason":{"en":"Bad.","zh-Hans":"坏了。"} """;
    private readonly Rig _rig = new();

    private sealed class Texts : IUpdateTexts
    {
        public string Get(string key) => key is "Closed" or "Withdrawn" ? key + " {0}" + (key == "Closed" ? "" : " {1}") : key;
    }

    private static RemoteControl? Parse(string json, string app = "0.1.0") => RemoteControl.Parse(Encoding.UTF8.GetBytes(json), app);

    private static RemoteControl Lists(string withdrawn = "", string closed = "", string notice = "null", string app = "0.1.0") =>
        Parse($$"""{"schema":1,"withdrawn":[{{withdrawn}}],"closed":[{{closed}}],"notice":{{notice}}}""", app)!;

    private static RemoteControl Gone(string product, string version) =>
        Lists($$"""{"product":"{{product}}","version":"{{version}}",{{Reason}}}""");

    private UpdateService Service(RemoteControl c) =>
        new(_rig.Machine, new UpdateHttp(_rig.Net), _rig.Store, _rig.Helper, _rig.UserInstaller, _rig.Keys, () => _rig.Now)
        {
            RetryDelay = TimeSpan.Zero, Control = () => c,
        };

    private RemoteControlSource Source() => new(new UpdateHttp(_rig.Net), _rig.Store, "0.1.0");

    private void Publish(string json) => _rig.Net.Files[RemoteControlSource.Address] = Encoding.UTF8.GetBytes(json);

    [Theory]
    [InlineData("")]
    [InlineData("<html>")]
    [InlineData("[]")]
    [InlineData("""{"withdrawn":[]}""")]
    [InlineData("""{"schema":2}""")]
    [InlineData("""{"schema":"1"}""")]
    public void AnotherFileIsNone(string json) => Assert.Null(Parse(json));

    [Fact]
    public void WrongEntriesAreLeftOutOneByOne()
    {
        var c = Lists(
            $$"""7,{"product":"kernel","version":"1.0.0"},{"product":"drivers","version":"new"},{"version":"1.0.0"},{"product":"drivers","version":"0.8.4",{{Reason}}}""",
            $$"""null,{"function":"format"},{"function":"wifi-fix","below":"soon"},{"function":"update-drivers"},{"function":["wifi-fix"]}""",
            """{"id":"Not An Id","text":{"en":"x"}}""");
        Assert.Equal("0.8.4", Assert.Single(c.Withdrawn).Version.ToString());
        // Closed also without a reason.
        Assert.Equal(new KeyValuePair<string, ControlText>("update-drivers", new("", "")), Assert.Single(c.Closed));
        Assert.Null(c.Notice);
        Assert.Empty(Parse("""{"schema":1,"withdrawn":{},"closed":7,"notice":"x"}""")!.Withdrawn);
    }

    [Theory]
    [InlineData("0.1.9", true)]
    [InlineData("0.2.0-ci.7", true)]
    [InlineData("0.2.0", false)]
    [InlineData("0.3.0", false)]
    public void BelowClosesOnlyOlderPrograms(string app, bool closed) =>
        Assert.Equal(closed, Lists(closed: """{"function":"wifi-fix","below":"0.2.0"}""", app: app).Closed.ContainsKey(RemoteControl.WifiFix));

    [Fact]
    public void TextsAreOnePlainLine()
    {
        var c = Lists(notice: """{"id":"a","text":{"en":" one\r\n\u202etwo\u200b\u0007 three "}}""");
        Assert.Equal(new ControlText("one two three", "one two three"), c.Notice!.Text);
        c = Lists(notice: $$"""{"id":"a","text":{"en":"{{string.Concat(Enumerable.Repeat("\U0001F600", 300))}}","zh-Hans":"\ud800"} }""");
        Assert.Equal(string.Concat(Enumerable.Repeat("\U0001F600", 200)), c.Notice!.Text.In("zh-CN"));
    }

    [Theory]
    [InlineData("https://github.com/gahingwoo/woa-rockchip/releases/tag/0.8.5", true)]
    [InlineData("http://github.com/gahingwoo/a", false)]
    [InlineData("https://github.com/other/a", false)]
    [InlineData("https://github.com/gahingwoo/../other/a", false)]
    [InlineData("https://github.com/gahingwoo/%2e%2e/other", false)]
    [InlineData("https://github.com.evil.example/gahingwoo/a", false)]
    [InlineData("https://github.com/gahingwoo/a\\n", false)]
    [InlineData("file:///c:/windows/system32/cmd.exe", false)]
    public void OnlyOurPagesAreLinks(string url, bool ok)
    {
        var n = Lists(notice: $$"""{"id":"a","text":{"en":"x"},"url":"{{url}}"}""").Notice!;
        Assert.Equal(ok ? url : null, n.Link?.AbsoluteUri);
    }

    [Fact]
    public async Task TheLastGoodCopyStays()
    {
        var s = Source();
        Assert.False(await s.RefreshAsync(default));
        Assert.Empty(s.Current.Closed);
        Publish("""{"schema":1,"closed":[{"function":"wifi-fix"}]}""");
        Assert.True(await s.RefreshAsync(default));
        Assert.False(await s.RefreshAsync(default));
        foreach (var bad in new[] { "<html>", """{"schema":1,"x":" """ + new string('x', 70_000) + "\"}" })
        {
            Publish(bad);
            Assert.False(await s.RefreshAsync(default));
        }
        _rig.Net.DeadHosts.Add("github.com");
        Assert.False(await s.RefreshAsync(default));
        Assert.Single(s.Current.Closed);
        Assert.Single(Source().Current.Closed);
        // From github.com only, whatever the mirrors are.
        Assert.All(_rig.Net.Requests, r => Assert.Equal(RemoteControlSource.Address, r.Url));
    }

    [Fact]
    public async Task AClosedNoticeDoesNotComeBack()
    {
        Publish("""{"schema":1,"notice":{"id":"one","text":{"en":"x"}}}""");
        var s = Source();
        await s.RefreshAsync(default);
        Assert.NotNull(s.Current.Notice);
        s.CloseNotice();
        Assert.Null(s.Current.Notice);
        Assert.Null(Source().Current.Notice);
        Publish("""{"schema":1,"notice":{"id":"two","text":{"en":"x"}}}""");
        s = Source();
        await s.RefreshAsync(default);
        Assert.Equal("two", s.Current.Notice!.Id);
    }

    // ---- for one kind of board -------------------------------------------------

    private const string OnBoards = """
        {"schema":1,
         "withdrawn":[{"product":"app","version":"0.0.9"}],
         "closed":[{"function":"wifi-fix","reason":{"en":"All."}},{"function":"ssh","reason":{"en":"All."}}],
         "open":[{"function":"driver-off"}],
         "boards":{
           "rk3588":{"closed":[{"function":"update-drivers","reason":{"en":"Here."}},{"function":"driver-off"},{"function":"ssh","reason":{"en":"Here."}}],
                     "withdrawn":[{"product":"drivers","version":"0.9.3"}]},
           "tspi3m":{"open":[{"function":"driver-reinstall"},{"function":"wifi-fix"},{"function":"graphics-guard","from":"0.3.0"}],
                     "closed":[{"function":"update-app","below":"0.1.0"}]},
           "rk3576":{"open":[{"function":"other-rk3576"}]}}}
        """;

    [Fact]
    public void ABoardCanHaveItsOwnEntries()
    {
        var all = Parse(OnBoards)!;
        // Without a board, or on one that is not named, only what is for all.
        foreach (var c in new[] { all, all.For(null), all.For("cm5io"), all.For("nonsense") })
        {
            Assert.Equal(new[] { "ssh", "wifi-fix" }, c.Closed.Keys.Order());
            Assert.Equal(new[] { RemoteControl.DriverOff }, c.Opened);
            Assert.Single(c.Withdrawn);
            Assert.True(c.IsOpen("update-drivers"));
            Assert.True(c.IsHidden(RemoteControl.AnyRk3576));
        }
        // Closed on one board only, with its own reason, also what is open for all.
        var rk = all.For("rk3588");
        Assert.Equal("Here.", rk.ClosedUpdate("graphics")?.En);
        Assert.Equal("Here.", rk.Closed["ssh"].En);
        Assert.Equal((false, false), (rk.IsOpen(RemoteControl.DriverOff), rk.IsHidden(RemoteControl.DriverOff)));
        Assert.Equal(new[] { "0.0.9", "0.9.3" }, rk.Withdrawn.Select(w => w.Version.ToString()).Order());
        // Opened on one board only, also what is closed for all.
        var t = all.For("tspi3m");
        Assert.Equal((true, true, true), (t.IsOpen(RemoteControl.DriverReinstall), t.IsOpen(RemoteControl.WifiFix), t.IsOpen(RemoteControl.DriverOff)));
        Assert.Equal((false, true), (t.IsOpen(RemoteControl.Ssh), t.IsHidden(RemoteControl.GraphicsGuard)));
        // below and from count here too.
        Assert.True(t.IsOpen("update-app"));
        Assert.True(Parse(OnBoards, "0.3.0")!.For("tspi3m").IsOpen(RemoteControl.GraphicsGuard));
        Assert.True(all.For("rk3576").IsOpen(RemoteControl.AnyRk3576));
    }

    [Fact]
    public void ClosedGoesBeforeOpenAndThisComputerBeforeAll()
    {
        var c = Parse("""{"schema":1,"boards":{"tspi3m":{"open":[{"function":"driver-off"}],"closed":[{"function":"driver-off"}]}}}""")!.For("tspi3m");
        Assert.False(c.IsOpen(RemoteControl.DriverOff));
        Assert.True(c.With(new Dictionary<string, bool> { [RemoteControl.DriverOff] = true }).IsOpen(RemoteControl.DriverOff));
        c = Parse(OnBoards)!.For("tspi3m").With(new Dictionary<string, bool> { [RemoteControl.DriverReinstall] = false });
        Assert.False(c.IsOpen(RemoteControl.DriverReinstall));
    }

    [Theory]
    [InlineData("7")]
    [InlineData("null")]
    [InlineData("[{\"rk3588\":{}}]")]
    [InlineData("""{"rk3588":7,"tspi3m":["ssh"],"rk3576":null}""")]
    [InlineData("""{"rk3588":{"closed":7,"open":{},"withdrawn":"x"},"tspi3m":{"closed":[7,null,{"function":"format"},{"function":"ssh","below":"soon"}],"open":[{"function":"format"}]}}""")]
    [InlineData("""{"RK3588":{"closed":[{"function":"ssh"}]},"tspi9":{"closed":[{"function":"ssh"}]},"":{"closed":[{"function":"ssh"}]}}""")]
    public void NonsenseForABoardLeavesTheRest(string boards)
    {
        var all = Parse($$"""{"schema":1,"closed":[{"function":"wifi-fix"}],"boards":{{boards}}}""")!;
        foreach (var id in Boards.Ids.Append("tspi9").Append(""))
        {
            Assert.Equal(new[] { "wifi-fix" }, all.For(id).Closed.Keys);
            Assert.Empty(all.For(id).Opened);
            Assert.Empty(all.For(id).Withdrawn);
        }
    }

    // As the window, rktool and the graphics guard read it.
    [Fact]
    public async Task TheSourceTakesTheEntriesOfItsBoard()
    {
        Publish(OnBoards);
        var http = new UpdateHttp(_rig.Net);
        Assert.Equal("tspi3m", _rig.Machine.KnownAs);
        var here = new RemoteControlSource(http, _rig.Store, "0.1.0", () => LocalFeatures.Read(_rig.Registry), () => _rig.Machine.KnownAs);
        Assert.True(here.Current.IsHidden(RemoteControl.DriverReinstall));
        Assert.True(await here.RefreshAsync(default));
        Assert.True(here.Current.IsOpen(RemoteControl.DriverReinstall));
        // The kept copy too, and the choice on this computer first.
        _rig.Registry.SetDword(LocalFeatures.Key, RemoteControl.DriverReinstall, 0);
        Assert.False(new RemoteControlSource(http, _rig.Store, "0.1.0", () => LocalFeatures.Read(_rig.Registry), () => _rig.Machine.KnownAs)
            .Current.IsOpen(RemoteControl.DriverReinstall));
        // The name of a board of others is known before it is open.
        _rig.Registry.SetString(RegistryPaths.Bios, "SystemProductName", "Some Board");
        _rig.Registry.SetString(RegistryPaths.Enum + @"\ACPI\RKCP7402\0", "DeviceDesc", "x");
        Assert.Equal((null, "rk3576"), (_rig.Machine.DriverBoard, _rig.Machine.KnownAs));
        Assert.True(new RemoteControlSource(http, _rig.Store, "0.1.0", null, () => _rig.Machine.KnownAs).Current.IsOpen(RemoteControl.AnyRk3576));
    }

    [Fact]
    public async Task AVersionCanBeWithdrawnForOneBoard()
    {
        foreach (var v in new[] { "0.9.2", "0.9.3" })
            _rig.Release(Products.DriverRepo, v, false, ($"rockchip-drivers-arm64-{v}.zip", Rig.DriverZip(v, ("maliwddm", Rig.Inf("gpu", "12/20/2026", "3.0.0.2")))));
        foreach (var (board, version) in new[] { ("tspi3m", "0.9.2"), ("cm5io", "0.9.3") })
        {
            var c = Parse("""{"schema":1,"boards":{"tspi3m":{"withdrawn":[{"product":"drivers","version":"0.9.3"}]}}}""")!.For(board);
            Assert.Equal(version, (await Service(c).GetAsync(CheckMode.Now, default)).Items.Single(i => i.Id == "drivers").Available);
        }
    }

    // The release that holds the file is no version of the program.
    [Fact]
    public async Task TheReleaseOfTheFileIsNoUpdate()
    {
        _rig.Release(Products.AppRepo, "0.1.0", false, ("rockchip-tools-0.1.0-windows-arm64.zip", "x"u8.ToArray()));
        _rig.Release(Products.AppRepo, "cloud", true, ("control.json", "{}"u8.ToArray()));
        var s = _rig.Service();
        s.Options = s.Options with { PreReleases = true };
        var app = (await s.GetAsync(CheckMode.Now, default)).Items.Single(i => i.Id == "app");
        Assert.Equal((UpdateStatus.UpToDate, "0.1.0"), (app.Status, app.Available));
    }

    [Fact]
    public async Task AWithdrawnVersionIsNotOfferedAndNotInstalled()
    {
        foreach (var v in new[] { "0.2.0", "0.3.0" })
            _rig.Release(Products.AppRepo, v, false, ($"rockchip-tools-{v}-windows-arm64.zip", "x"u8.ToArray()));
        var s = Service(Gone("app", "0.3.0"));
        var app = (await s.GetAsync(CheckMode.Now, default)).Items.Single(i => i.Id == "app");
        Assert.Equal((UpdateStatus.Available, "0.2.0", (Withdrawn?)null), (app.Status, app.Available, app.Withdrawn));
        var r = await s.InstallAsync(new Dictionary<string, string> { ["app"] = "0.3.0" }, null, default);
        Assert.Equal("not_in_list", Assert.Single(r.Items).Error);
        app = (await Service(Gone("app", "0.1.0")).GetAsync(CheckMode.Now, default)).Items.Single(i => i.Id == "app");
        Assert.Equal((UpdateStatus.Available, "0.3.0", "Bad."), (app.Status, app.Available, app.Withdrawn?.Reason.En));
    }

    [Fact]
    public async Task WithdrawnDriversAreKnownByWhatIsInstalled()
    {
        byte[] old = Rig.Inf("gpu", "12/01/2026", "3.0.0.1"), bad = Rig.Inf("gpu", "12/20/2026", "3.0.0.2");
        foreach (var (v, inf) in new[] { ("0.8.3", old), ("0.8.4", bad) })
            _rig.Release(Products.DriverRepo, v, false, ($"rockchip-drivers-arm64-{v}.zip", Rig.DriverZip(v, ("maliwddm", inf))));
        async Task<UpdateItem> Drivers() =>
            (await Service(Gone("drivers", "0.8.4")).GetAsync(CheckMode.Now, default)).Items.Single(i => i.Id == "drivers");

        _rig.Driver("oem1.inf", "maliwddm.inf", old);
        var d = await Drivers();
        Assert.Equal((UpdateStatus.UpToDate, "0.8.3", "0.8.3", (Withdrawn?)null), (d.Status, d.Installed, d.Available, d.Withdrawn));
        _rig.Driver("oem1.inf", "maliwddm.inf", bad);
        d = await Drivers();
        Assert.Equal((UpdateStatus.UpToDate, "0.8.4", "0.8.3", "坏了。"), (d.Status, d.Installed, d.Available, d.Withdrawn?.Reason.Zh));
    }

    [Fact]
    public async Task ThePagesSayWhy()
    {
        var b = new FakeBackend { Control = Lists(closed: $$"""{"function":"update-drivers",{{Reason}}},{"function":"wifi-fix",{{Reason}}}""") };
        b.Updates = b.Updates with
        {
            Items = b.Updates.Items.Select(i => i.Id == "app" ? i with { Withdrawn = Gone("app", "0.1.0").Withdrawn[0] } : i).ToList(),
        };
        var vm = new UpdatesViewModel(b, new Texts(), "zh-CN");
        await vm.LoadAsync();
        var drivers = vm.Rows.Single(r => r.Id == "drivers");
        Assert.Equal((true, false, "Closed 坏了。"), (drivers.CanInstall, drivers.IsOpen, drivers.Note));
        Assert.False(vm.CanInstallAll);
        var app = vm.Rows.Single(r => r.Id == "app");
        Assert.Equal(("State_Withdrawn", "Withdrawn 0.1.0 坏了。\nNote_app"), (app.State, app.Note));

        var fixes = new FixesViewModel(b, new Texts(), "en");
        await fixes.FixWifiAsync();
        Assert.Equal((false, "Closed Bad."), (fixes.IsReady, fixes.ClosedText));
        Assert.DoesNotContain("wifi fix en", b.Calls);

        b.Control = RemoteControl.Empty;
        await vm.ControlChangedAsync();
        Assert.True(vm.CanInstallAll);
        Assert.True(vm.Rows.Single(r => r.Id == "drivers").IsOpen);
        Assert.True(fixes.IsReady);
    }

    [Fact]
    public void TheNoticeIsThereUntilItIsClosed()
    {
        var vm = new OverviewViewModel(new FakeBackend { Control = Lists(notice: """{"id":"a","text":{"en":"x","zh-Hans":"字"}}""") }) { Language = "zh-CN" };
        Assert.Equal((true, "字", false), (vm.HasNotice, vm.NoticeText, vm.HasNoticeLink));
        vm.CloseNotice();
        Assert.False(vm.HasNotice);
    }

    public void Dispose() => _rig.Dispose();
}
