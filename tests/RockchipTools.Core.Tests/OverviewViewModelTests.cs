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
        new List<DiskInfo> { new DiskInfo("eMMC", 64L * 1073741824, null, "emmc") });

    [Fact]
    public async Task LoadFillsValues()
    {
        var backend = new FakeBackend { Overview = Sample() };
        var vm = new OverviewViewModel(backend) { Placeholder = "n/a" };

        await vm.LoadAsync();

        Assert.Contains("system", backend.Calls);
        Assert.False(vm.IsBusy);
        Assert.False(vm.HasError);
        Assert.Equal("TaishanPi 3M", vm.BoardName);
        Assert.Equal("RK3576", vm.Soc);
        Assert.Equal("0.6.2", vm.FirmwareVersion);
        Assert.Equal("n/a", vm.FirmwareBuild);
        Assert.Equal("22631", vm.WindowsBuild);
        Assert.Equal("n/a", vm.WindowsEdition);
        Assert.Equal(2, vm.UpdateCount);
        Assert.True(vm.HasDrivers);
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
        Assert.Equal("RK3576", vm.Soc);
    }

    // Temperatures and drivers take seconds on a board.
    [Fact]
    public async Task APartThatTakesLongHoldsNothingUp()
    {
        var slow = new TaskCompletionSource();
        var backend = new FakeBackend { Overview = Sample(), Slow = { ["temperatures"] = slow.Task } };
        var vm = new OverviewViewModel(backend) { Texts = new KeyTexts() };
        var load = vm.LoadAsync();
        Assert.False(load.IsCompleted);
        Assert.Equal("TaishanPi 3M", vm.BoardName);
        Assert.True(vm.HasDrivers);
        Assert.Equal("2", vm.UpdateCountText);
        Assert.False(vm.HasTemperatures);
        Assert.Equal("Reading Wait_temperatures", vm.WaitingText);
        Assert.True(vm.IsBusy);
        slow.SetResult();
        await load;
        Assert.True(vm.HasTemperatures);
        Assert.Equal("", vm.WaitingText);
    }

    [Fact]
    public async Task TheLastValuesAreThereBeforeTheNewOnes()
    {
        var backend = new FakeBackend { Overview = Sample() };
        backend.Last = new KnownView([new DriverInfo("gpu", "Mali GPU", "1.0", "2026-01-01", "ok")], backend.Updates, null);
        var vm = new OverviewViewModel(backend);
        await vm.ShowLastAsync();
        Assert.DoesNotContain("drivers", backend.Calls);
        Assert.Equal("TaishanPi 3M", vm.BoardName);
        Assert.Equal("1.0", vm.Drivers[0].Value);
        Assert.Equal("2", vm.UpdateCountText);
        await vm.LoadAsync();
        Assert.Equal("2026-12-01", vm.Drivers[0].Detail);
    }

    private sealed class KeyTexts : IUpdateTexts
    {
        public string Get(string key) => key == "Waiting" ? "Reading {0}" : key;
    }
}
