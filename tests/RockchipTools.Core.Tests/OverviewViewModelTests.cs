// SPDX-License-Identifier: GPL-2.0-only
using System.Collections.Generic;
using System.Threading.Tasks;
using RockchipTools.Core;
using RockchipTools.Core.ViewModels;
using Xunit;

namespace RockchipTools.Core.Tests;

public class OverviewViewModelTests
{
    private static Overview Sample() => new Overview(
        new BoardInfo("tspi3m", "TaishanPi 3M", "RK3576"),
        new FirmwareInfo("0.6.2", null),
        new WindowsInfo(22631, null),
        new List<DriverInfo> { new DriverInfo("gpu", "Mali GPU", null, "2026-12-01", "ok") },
        new List<TemperatureReading>
        {
            new TemperatureReading("soc", "SoC", 45300),
            new TemperatureReading("gpu", "GPU", null),
        },
        new List<DiskInfo> { new DiskInfo("eMMC", 64L * 1073741824, null, "emmc") },
        new List<UpdateInfo>
        {
            new UpdateInfo("fw", "firmware", "0.6.2", "0.6.3"),
            new UpdateInfo("gpu", "driver", "1.0", "1.0"),
            new UpdateInfo("npu", "driver", "1.0", null),
        });

    [Fact]
    public async Task LoadFillsValues()
    {
        var backend = new FakeBackend { Overview = Sample() };
        var vm = new OverviewViewModel(backend) { Placeholder = "n/a" };

        await vm.LoadAsync();

        Assert.Contains("overview", backend.Calls);
        Assert.False(vm.IsBusy);
        Assert.False(vm.HasError);
        Assert.Equal("TaishanPi 3M", vm.BoardName);
        Assert.Equal("RK3576", vm.Soc);
        Assert.Equal("0.6.2", vm.FirmwareVersion);
        Assert.Equal("n/a", vm.FirmwareBuild);
        Assert.Equal("22631", vm.WindowsBuild);
        Assert.Equal("n/a", vm.WindowsEdition);
        Assert.Equal(1, vm.UpdateCount);
        Assert.Equal("n/a", vm.Drivers[0].Value);
        Assert.Equal("45.3 \u00B0C", vm.Temperatures[0].Value);
        Assert.Equal("n/a", vm.Temperatures[1].Value);
        Assert.Equal("n/a / 64.0 GB", vm.Disks[0].Value);
    }

    [Fact]
    public async Task BackendErrorSetsErrorCode()
    {
        var backend = new FakeBackend { FailWith = new BackendError("helper_missing", "no helper") };
        var vm = new OverviewViewModel(backend);

        await vm.LoadAsync();

        Assert.True(vm.HasError);
        Assert.Equal("helper_missing", vm.ErrorCode);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task ErrorClearsAfterGoodLoad()
    {
        var backend = new FakeBackend { FailWith = new BackendError("helper_missing", "no helper") };
        var vm = new OverviewViewModel(backend);
        await vm.LoadAsync();

        backend.FailWith = null;
        await vm.LoadAsync();

        Assert.False(vm.HasError);
        Assert.Null(vm.ErrorCode);
        Assert.NotNull(vm.Overview);
    }
}
