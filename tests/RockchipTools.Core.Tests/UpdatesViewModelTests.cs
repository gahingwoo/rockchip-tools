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
        Assert.Equal(7, vm.Rows.Count);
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
        Assert.Equal(new[] { "drivers", "tools" }, vm.AllIds);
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
        Assert.Equal(new[] { "update install drivers tools", "updates Cached" }, b.Calls);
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
            InstallResult = new UpdateResult([new("drivers", "install_failed", true), new("tools", "unheard", false)], false, false),
        };
        var vm = Make(b);
        await vm.LoadAsync();
        await vm.InstallAsync((await vm.PreviewAsync(vm.AllIds))!);
        Assert.Equal("Name_drivers: Error_install_failed ResultUndone\nName_tools: other unheard", vm.ResultText);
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
}
