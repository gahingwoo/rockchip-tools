// SPDX-License-Identifier: GPL-2.0-only
using System.Collections.Generic;
using System.Threading.Tasks;
using RockchipTools.Core;
using RockchipTools.Core.ViewModels;
using Xunit;

namespace RockchipTools.Core.Tests;

public class UpdatesViewModelTests
{
    private static FakeBackend Backend()
    {
        var fake = new FakeBackend();
        fake.Overview = fake.Overview with
        {
            Updates = new List<UpdateInfo>
            {
                new UpdateInfo("net", "drivers", "1.0", "1.1"),
                new UpdateInfo("audio", "drivers", "2.0", "2.0"),
                new UpdateInfo("gpu", "graphics", null, "0.9"),
                new UpdateInfo("uefi", "firmware", "0.6.2", null),
            },
        };
        return fake;
    }

    [Fact]
    public async Task Load_groups_updates_by_kind()
    {
        var vm = new UpdatesViewModel(Backend());
        await vm.LoadAsync();

        Assert.Equal(2, vm.Drivers.Count);
        Assert.Single(vm.Graphics);
        Assert.Single(vm.Firmware);
        Assert.True(vm.Drivers[0].HasUpdate);
        Assert.False(vm.Drivers[1].HasUpdate);
        Assert.Equal("-", vm.Graphics[0].Installed);
        Assert.True(vm.Graphics[0].HasUpdate);
        Assert.False(vm.Firmware[0].HasUpdate);
        Assert.True(vm.AnyAvailable);
        Assert.True(vm.CanInstallAll);
        Assert.False(vm.FirmwareAvailable);
        Assert.True(vm.IsFirmware("uefi"));
        Assert.False(vm.IsFirmware("net"));
        Assert.Null(vm.ErrorCode);
    }

    [Fact]
    public async Task Install_calls_backend_and_reloads()
    {
        var fake = Backend();
        var vm = new UpdatesViewModel(fake);
        await vm.LoadAsync();
        fake.Calls.Clear();

        await vm.InstallAsync("net");

        Assert.Equal(new[] { "update install net", "overview" }, fake.Calls);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task InstallAll_installs_only_rows_with_an_update()
    {
        var fake = Backend();
        var vm = new UpdatesViewModel(fake);
        await vm.LoadAsync();
        fake.Calls.Clear();

        await vm.InstallAllAsync();

        Assert.Equal(new[] { "update install net", "update install gpu", "overview" }, fake.Calls);
    }

    [Fact]
    public async Task Backend_error_sets_error_code()
    {
        var fake = Backend();
        fake.FailWith = new BackendError("not_available", "no");
        var vm = new UpdatesViewModel(fake);

        await vm.InstallAsync("net");

        Assert.Equal("not_available", vm.ErrorCode);
        Assert.False(vm.IsBusy);
        Assert.False(vm.CanInstallAll);
    }
}
