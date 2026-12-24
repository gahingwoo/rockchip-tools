// SPDX-License-Identifier: GPL-2.0-only
using System.Collections.Generic;
using System.Threading.Tasks;
using RockchipTools.Core;
using RockchipTools.Core.ViewModels;
using Xunit;

namespace RockchipTools.Core.Tests;

public class DisksViewModelTests
{
    private static FakeBackend Backend()
    {
        var fake = new FakeBackend();
        fake.Overview = fake.Overview with
        {
            Disks = new List<DiskInfo>
            {
                new DiskInfo("eMMC", 64_000_000_000, 12_500_000_000, "emmc"),
                new DiskInfo("Stick", 500_000_000, null, null),
            },
        };
        fake.BootEntries = new List<BootEntry>
        {
            new BootEntry("windows", "Windows 11", true),
            new BootEntry("armbian", "Armbian", false),
        };
        return fake;
    }

    [Fact]
    public async Task Load_fills_disks_and_start_list()
    {
        var vm = new DisksViewModel(Backend());
        await vm.LoadAsync();

        Assert.Equal(2, vm.Disks.Count);
        Assert.Equal("64.0 GB", vm.Disks[0].Size);
        Assert.Equal("12.5 GB", vm.Disks[0].Free);
        Assert.Equal("500 MB", vm.Disks[1].Size);
        Assert.Equal("-", vm.Disks[1].Free);
        Assert.Equal("-", vm.Disks[1].Bus);
        Assert.Equal(2, vm.BootEntries.Count);
        Assert.True(vm.BootEntries[0].IsDefault);
        Assert.False(vm.BootEntries[1].IsDefault);
        Assert.Null(vm.ErrorCode);
    }

    [Fact]
    public async Task SetDefault_calls_backend_and_reloads_start_list()
    {
        var fake = Backend();
        var vm = new DisksViewModel(fake);
        await vm.LoadAsync();
        fake.Calls.Clear();

        await vm.SetDefaultAsync("armbian");

        Assert.Equal(new[] { "boot set-default armbian", "boot list" }, fake.Calls);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task Backend_error_sets_error_code()
    {
        var fake = Backend();
        fake.FailWith = new BackendError("helper_refused", "no");
        var vm = new DisksViewModel(fake);

        await vm.SetDefaultAsync("armbian");

        Assert.Equal("helper_refused", vm.ErrorCode);
        Assert.Empty(vm.BootEntries);
    }
}
