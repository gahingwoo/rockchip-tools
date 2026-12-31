// SPDX-License-Identifier: GPL-2.0-only
using RockchipTools.Core.Update;
using RockchipTools.Core.ViewModels;

namespace RockchipTools.Core.Tests;

public class UpdatesViewModelTests
{
    private sealed class KeyTexts : IUpdateTexts
    {
        public string Get(string key) => key switch
        {
            "Error_unheard" => "",
            "ErrorOther" => "other {0}",
            _ => key,
        };
    }

    private static UpdatesViewModel Make(FakeBackend b) => new(b, new KeyTexts());

    [Fact]
    public async Task LoadShowsWhatIsKnownThenAsksIfDue()
    {
        var b = new FakeBackend();
        var vm = Make(b);
        await vm.LoadAsync();
        Assert.Equal(new[] { "update options", "updates Cached", "updates IfDue" }, b.Calls);
        Assert.Equal(6, vm.Rows.Count);
        Assert.Equal("DriverChanges", vm.Rows[1].State);
        Assert.True(vm.Rows[1].CanInstall);
    }

    [Fact]
    public async Task GraphicsAndFirmwareForPcHaveNoButton()
    {
        var vm = Make(new FakeBackend());
        await vm.LoadAsync();
        Assert.False(vm.Rows.Single(r => r.Id == "graphics").CanInstall);
        Assert.False(vm.Rows.Single(r => r.Id == "firmware").CanInstall);
        Assert.Equal("Note_firmware_pc", vm.Rows.Single(r => r.Id == "firmware").Note);
        Assert.Equal("Install", vm.Rows.Single(r => r.Id == "charsiu").InstallText);
    }

    [Fact]
    public async Task UpdateAllTakesDriversOnceAndNeverFirmware()
    {
        var b = new FakeBackend();
        b.Updates = b.Updates with
        {
            Items = b.Updates.Items.Select(i => i.Id == "firmware" ? i with { Status = UpdateStatus.Available } : i).ToList(),
        };
        var vm = Make(b);
        await vm.LoadAsync();
        Assert.Equal(new[] { "drivers" }, vm.AllIds);
        Assert.True(vm.CanInstallAll);
    }

    [Fact]
    public async Task InstallReportsRestartAndReloads()
    {
        var b = new FakeBackend();
        var vm = Make(b);
        await vm.LoadAsync();
        var preview = await vm.PreviewAsync(vm.AllIds);
        b.Calls.Clear();
        await vm.InstallAsync(preview!);
        Assert.Equal(new[] { "update install drivers", "updates Cached" }, b.Calls);
        Assert.True(vm.RestartWindows);
        Assert.False(vm.IsInstalling);
        Assert.Equal("ResultDone", vm.ResultText);
        Assert.Null(vm.ErrorCode);
    }

    [Fact]
    public async Task FailureNamesTheItemAndSaysItWasUndone()
    {
        var b = new FakeBackend
        {
            InstallResult = new UpdateResult([new("drivers", "install_failed", true), new("charsiu", "unheard", false)], false, false),
        };
        var vm = Make(b);
        await vm.LoadAsync();
        await vm.InstallAsync((await vm.PreviewAsync(vm.AllIds))!);
        Assert.Equal("Name_drivers: Error_install_failed ResultUndone\nName_charsiu: other unheard", vm.ResultText);
        Assert.Equal("install_failed", vm.ErrorCode);
        Assert.False(vm.RestartWindows);
    }

    [Fact]
    public async Task ErrorOfTheCheckIsShownWithTheOldRows()
    {
        var b = new FakeBackend();
        b.Updates = b.Updates with { Error = "offline" };
        var vm = Make(b);
        await vm.CheckAsync();
        Assert.Equal("offline", vm.ErrorCode);
        Assert.NotEmpty(vm.Rows);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task TheLastRowsAreThereWhileTheDriversAreReadAndCannotBeInstalled()
    {
        var slow = new TaskCompletionSource();
        var b = new FakeBackend { Slow = { ["updates Cached"] = slow.Task } };
        b.Last = new KnownView(null, b.Updates, null);
        var vm = Make(b);
        var load = vm.LoadAsync();
        Assert.False(load.IsCompleted);
        Assert.Equal("WaitDrivers", vm.WaitingText);
        Assert.Equal(6, vm.Rows.Count);
        Assert.DoesNotContain(vm.Rows, r => r.IsOpen);
        Assert.False(vm.CanInstallAll);
        slow.SetResult();
        await load;
        Assert.True(vm.Rows.Single(r => r.Id == "drivers").IsOpen);
        Assert.True(vm.CanInstallAll);
    }

    [Theory]
    [InlineData("en-US", "Not installed", "Installed with the drivers.", "Graphics (GPU)")]
    [InlineData("zh-Hans", "未安装", "随驱动一起安装。", "显卡")]
    public async Task APartWithoutADriverSaysSo(string language, string state, string how, string graphics)
    {
        var b = new FakeBackend
        {
            Updates = new UpdateOverview(
            [
                new("drivers", UpdateStatus.Available, "2026-12-13", "0.9.5", 2, null, null),
                new("graphics", UpdateStatus.NotInstalled, null, "3.13.28.844", 1, null, null),
                new("npu", UpdateStatus.NotInstalled, null, "8.12.15.369", 1, "npu", null),
            ], null, null),
        };
        var texts = new RealTexts(language);
        var vm = new UpdatesViewModel(b, texts);
        await vm.LoadAsync();
        var npu = vm.Rows.Single(r => r.Id == "npu");
        Assert.Equal(("-", state, false), (npu.Installed, npu.State, npu.CanInstall));
        Assert.Equal($"{how}\n{texts.Get("Note_npu")}", npu.Note);
        Assert.Equal(how, vm.Rows.Single(r => r.Id == "graphics").Note);
        // "Update all" reaches it through the drivers.
        Assert.Equal(["drivers"], vm.AllIds);
        Assert.Equal(graphics, vm.DriverName(new DriverRow("long", null, "1") { Dir = "maliwddm" }));
    }

    [Fact]
    public async Task DriversOfWhichNoneWouldComeHaveNoButton()
    {
        var b = new FakeBackend
        {
            Updates = new UpdateOverview([new("drivers", UpdateStatus.NotInstalled, null, "0.9.5", 0, null, null)], null, null),
        };
        var vm = Make(b);
        await vm.LoadAsync();
        Assert.Equal(("State_NotInstalled", false), (vm.Rows[0].State, vm.Rows[0].CanInstall));
    }

    // The folders of the driver package: tools/rk3576-drivers/drivers.tsv of woa-rockchip.
    [Theory]
    [InlineData("en-US")]
    [InlineData("zh-Hans")]
    public void EveryDriverHasAShortName(string language)
    {
        var vm = new UpdatesViewModel(new FakeBackend(), new RealTexts(language));
        foreach (var dir in ("dwcsdhc dwcmshc wp-dwcmshc rk3xnvme rk3xnvme11 rk3xgpio rk3xi2c pl330dma dwc_eqos dwc_eqos10 " +
            "rk3xspi vdpu383 rk3xsaradc rk3xuart rk806pwrkey rkled rkeeprom gt9271 ft5x06 gp7101 bcm4345bt bcmwlwdi bcmwlwifi " +
            "rk3xi2sbus wp-rk3xi2sbus wp-csaudiork3x wp-es8323 csaudiork3x es8323 rk809codec rk3576-null rkcp0d20-ehci rkohci " +
            "rtw8852bewifi rtkbtusb rkvenc rkusbcpd rk3xhdmirx maliwddm malivop rknpu rknpumcdm rknpu-kmdf").Split(' '))
        {
            var name = vm.DriverName(new DriverRow("long", null, "1") { Dir = dir });
            Assert.True(name != "long" && name.Length <= 30, $"{dir}: {name}");
        }
    }

    [Fact]
    public void ADriverWithoutAShortNameKeepsItsText()
    {
        var vm = new UpdatesViewModel(new FakeBackend(), new RealTexts("zh-Hans"));
        Assert.Equal("Something new (SoC)", vm.DriverName(new DriverRow("Something new (SoC)", null, "1") { Dir = "newthing" }));
    }

    // The texts of the window itself.
    private sealed class RealTexts(string language) : IUpdateTexts
    {
        private readonly Dictionary<string, string> _texts = System.Xml.Linq.XDocument
            .Load(typeof(RealTexts).Assembly.GetManifestResourceStream($"Updates.{language}.resw")!)
            .Root!.Elements("data").ToDictionary(d => d.Attribute("name")!.Value, d => d.Element("value")!.Value);

        public string Get(string key) => _texts.GetValueOrDefault(key) ?? "";
    }

    [Theory]
    [InlineData("en-US", "What is new", "Release notes")]
    [InlineData("zh-Hans", "更新内容", "发布说明")]
    public async Task TheLinkSpeaksOfNewsOnlyWhenSomethingNewerIsThere(string language, string news, string notes)
    {
        const string link = "https://github.com/gahingwoo/woa-rockchip/releases/tag/0.8.3";
        var b = new FakeBackend
        {
            Updates = new UpdateOverview(
            [
                new("app", UpdateStatus.UpToDate, "0.1.0", "0.1.0", 0, null, link),
                new("drivers", UpdateStatus.Available, "2026-12-13", "0.8.3", 5, null, link),
                new("graphics", UpdateStatus.Available, "3.13.28.844", "3.13.28.844", 1, null, link),
                new("npu", UpdateStatus.RestartPending, "0.4.1.0", "0.4.2.0", 0, null, link),
                new("charsiu", UpdateStatus.NotInstalled, null, "0.4.0", 0, null, link),
                new("firmware", UpdateStatus.Manual, "0.6.3", "0.7.0", 0, "firmware_pc", link),
            ], null, null),
        };
        var vm = new UpdatesViewModel(b, new RealTexts(language));
        await vm.LoadAsync();
        Assert.Equal([notes, news, notes, notes, notes, news], vm.Rows.Select(r => r.LinkText));
        // Newer than the newest release, and a firmware of somebody else.
        Assert.False(new UpdateItem("app", UpdateStatus.UpToDate, "0.2.0", "0.1.0", 0, null, link).HasNewer);
        Assert.False(new UpdateItem("firmware", UpdateStatus.Manual, "EDK II", "0.7.0", 0, "firmware_other", link).HasNewer);
    }
}
