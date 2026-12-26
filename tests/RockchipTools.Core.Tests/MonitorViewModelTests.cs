// SPDX-License-Identifier: GPL-2.0-only
using System.Collections.Generic;
using System.Threading.Tasks;
using RockchipTools.Core;
using RockchipTools.Core.Testing;
using RockchipTools.Core.ViewModels;
using Xunit;

namespace RockchipTools.Core.Tests;

public class MonitorViewModelTests
{
    private static MonitorSample Sample(double? cpu) => new MonitorSample(
        new List<TemperatureReading> { new TemperatureReading("soc", "SoC", 51000) },
        new CpuSample(cpu, new List<ClusterSample>
        {
            new ClusterSample("little", 1800000000),
            new ClusterSample("big", null),
        }),
        new DeviceSample(250.0, 800000000),
        new DeviceSample(null, null));

    [Fact]
    public async Task SampleFillsValues()
    {
        var backend = new FakeBackend { Monitor = Sample(37.4) };
        var vm = new MonitorViewModel(backend) { Placeholder = "n/a" };

        await vm.SampleAsync();

        Assert.Contains("monitor", backend.Calls);
        Assert.False(vm.HasError);
        Assert.Equal("51.0 \u00B0C", vm.Temperatures[0].Value);
        Assert.Equal(37.4, vm.CpuLoad);
        Assert.Equal("37 %", vm.CpuLoadText);
        Assert.Equal("1800 MHz", vm.Clusters[0].Value);
        Assert.Equal("n/a", vm.Clusters[1].Value);
        Assert.Equal(100.0, vm.GpuLoad);
        Assert.Equal("800 MHz", vm.GpuClock);
        Assert.Equal(0.0, vm.NpuLoad);
        Assert.Equal("n/a", vm.NpuLoadText);
        // No numbers from the NPU: the window leaves it out.
        Assert.True(vm.HasGpu);
        Assert.False(vm.HasNpu);
        Assert.True(vm.HasTemperatures);
    }

    [Fact]
    public async Task ASensorHasTheNameOfItsPlace()
    {
        var backend = new FakeBackend
        {
            Monitor = Sample(1) with
            {
                Temperatures = [new("a", "TZ05", 1000) { Place = ZoneNames.PlaceOf("RK3588", "TZ05") }, new("b", "TZ99", 1000)],
            },
        };
        var vm = new MonitorViewModel(backend) { ZoneTexts = new Texts() };
        await vm.SampleAsync();
        Assert.Equal(new[] { "Graphics", "TZ99" }, vm.Temperatures.Select(t => t.Name));
        Assert.Null(ZoneNames.PlaceOf(null, "TZ05"));
        Assert.Equal("cpu", ZoneNames.PlaceOf("RK3566", "TCPU"));
    }

    private sealed class Texts : IUpdateTexts
    {
        public string Get(string key) => key == "Zone_gpu" ? "Graphics" : "";
    }

    [Fact]
    public async Task HistoryIsBounded()
    {
        var backend = new FakeBackend { Monitor = Sample(1.0) };
        var vm = new MonitorViewModel(backend);

        for (int i = 0; i < MonitorViewModel.HistoryLimit + 5; i++)
        {
            backend.MonitorSettings = Sample(i);
            await vm.SampleAsync();
        }

        Assert.Equal(MonitorViewModel.HistoryLimit, vm.History.Count);
        Assert.Equal(5.0, vm.History[0].Cpu.LoadPercent);
        Assert.Same(vm.Latest, vm.History[vm.History.Count - 1]);
    }

    [Fact]
    public async Task BackendErrorKeepsHistory()
    {
        var backend = new FakeBackend { Monitor = Sample(10.0) };
        var vm = new MonitorViewModel(backend);
        await vm.SampleAsync();

        backend.FailWith = new BackendError("backend_failed", "gone");
        await vm.SampleAsync();

        Assert.True(vm.HasError);
        Assert.Equal("backend_failed", vm.ErrorCode);
        Assert.Single(vm.History);
    }

    [Fact]
    public async Task OptionsGoToTheBackendAndComeBack()
    {
        var backend = new FakeBackend();
        var vm = new MonitorViewModel(backend);
        Assert.False(vm.HasOptions);
        await vm.LoadOptionsAsync();
        Assert.True(vm.HasOptions);
        await vm.SetOptionsAsync(vm.Options! with { Place = MonitorPlace.OnTop, StartWithWindows = false });
        Assert.Equal(new MonitorOptions(MonitorPlace.OnTop, false, true, false), backend.MonitorSettings);
        Assert.False(await vm.RefreshOptionsAsync());
        backend.MonitorSettings = backend.MonitorSettings! with { ClickThrough = true };        // the monitor's own menu
        Assert.True(await vm.RefreshOptionsAsync());
        Assert.True(vm.Options!.ClickThrough);
        await vm.ResetPlaceAsync();
        await vm.ShowMonitorAsync();
        Assert.Equal((1, 1), (backend.MonitorResets, backend.MonitorShows));
        backend.MonitorSettings = null;
        await vm.LoadOptionsAsync();
        Assert.False(vm.HasOptions);
    }

    // The values are rk-monitor's (tools/rk-monitor/rkmon.c in woa-rockchip).
    [Fact]
    public void SettingsAreTheOnesOfTheMonitor()
    {
        FakeRegistry user = new(), machine = new();
        var settings = new MonitorSettings(user, machine);
        Assert.Equal(new MonitorOptions(MonitorPlace.WhenOpened, false, true, true), settings.Read());
        machine.SetDword(MonitorSettings.Key, "Widget", 1);
        Assert.Equal(MonitorPlace.Desktop, settings.Read().Place);
        var mine = new MonitorOptions(MonitorPlace.OnTop, true, false, false);
        settings.Write(mine);
        Assert.Equal(mine, settings.Read());
        Assert.Equal(1u, user.ReadDword(MonitorSettings.Key, "NoAutostart"));
        user.SetDword(MonitorSettings.Key, "WidgetX", 5);
        settings.ResetPlace();
        Assert.Null(user.ReadDword(MonitorSettings.Key, "WidgetX"));
        user.SetDword(MonitorSettings.Key, "WidgetPlace", 9);
        Assert.Equal(MonitorPlace.Desktop, settings.Read().Place);
    }
}
