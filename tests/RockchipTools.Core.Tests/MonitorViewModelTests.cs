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
    [Fact]
    public async Task OptionsGoToTheBackendAndComeBack()
    {
        var backend = new FakeBackend();
        var vm = new MonitorViewModel(backend);
        Assert.False(vm.HasOptions || vm.IsMissing);
        await vm.LoadOptionsAsync();
        Assert.True(vm.HasOptions);
        await vm.SetOptionsAsync(vm.Options! with { Place = MonitorPlace.OnTop, StartWithWindows = false });
        Assert.Equal(new MonitorOptions(MonitorPlace.OnTop, false, true, false) { HasOpacity = true }, backend.MonitorSettings);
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
        Assert.True(vm.IsMissing);
    }

    [Fact]
    public async Task ADragWritesTheFirstAndTheLastValue()
    {
        var backend = new FakeBackend();
        var vm = new MonitorViewModel(backend) { OpacityPause = TimeSpan.FromMilliseconds(50) };
        await vm.LoadOptionsAsync();
        Assert.True(vm.HasOpacity);
        var first = vm.SetOpacityAsync(75);
        foreach (var p in new[] { 70, 65, 60, 55 }) await vm.SetOpacityAsync(p);
        await first;
        Assert.Equal(new int?[] { 75, 55 }, backend.MonitorOpacities);
        Assert.Equal(55, vm.Options!.Opacity);
        Assert.False(vm.IsBusy);
        await vm.SetOptionsAsync(vm.Options with { ClickThrough = true });
        Assert.Equal(55, vm.Options!.Opacity);
        await vm.SetOpacityAsync(null);
        Assert.Null(vm.Options!.Opacity);
        // An error is shown, and the next step of the slider is written again.
        backend.FailWith = new BackendError("denied", "no");
        await vm.SetOpacityAsync(40);
        Assert.Equal("denied", vm.ErrorCode);
        backend.FailWith = null;
        await vm.SetOpacityAsync(45);
        Assert.Null(vm.ErrorCode);
        Assert.Equal(45, backend.MonitorSettings!.Opacity);
    }

    [Fact]
    public async Task AnOldMonitorHasNoOpacity()
    {
        var backend = new FakeBackend();
        backend.MonitorSettings = backend.MonitorSettings! with { HasOpacity = false };
        var vm = new MonitorViewModel(backend);
        await vm.LoadOptionsAsync();
        Assert.True(vm.HasOptions);
        Assert.False(vm.HasOpacity);
        Assert.False(MonitorSettings.KnowsOpacity(0, 1));
        Assert.True(MonitorSettings.KnowsOpacity(0, 2) && MonitorSettings.KnowsOpacity(1, 0));
    }

    [Fact]
    public void TheOpacityIsTheUsersThenTheMachines()
    {
        FakeRegistry user = new(), machine = new();
        var settings = new MonitorSettings(user, machine);
        Assert.Null(settings.Read(true).Opacity);
        machine.SetDword(MonitorSettings.Key, "WidgetOpacity", 400);
        Assert.Equal(100, settings.Read(true).Opacity);
        Assert.Null(settings.Read().Opacity);
        settings.WriteOpacity(5);
        Assert.Equal(20u, user.ReadDword(MonitorSettings.Key, "WidgetOpacity"));
        user.SetDword(MonitorSettings.Key, "WidgetOpacity", 0);
        Assert.Equal(20, settings.Read(true).Opacity);
        settings.Write(settings.Read(true));
        Assert.Equal(0u, user.ReadDword(MonitorSettings.Key, "WidgetOpacity"));
        settings.WriteOpacity(null);
        Assert.False(user.HasValue(MonitorSettings.Key, "WidgetOpacity"));
    }

    [Fact]
    public void ASensorHasItsPlace()
    {
        Assert.Equal("gpu", ZoneNames.PlaceOf("RK3588", "TZ05"));
        Assert.Null(ZoneNames.PlaceOf(null, "TZ05"));
        Assert.Equal("cpu", ZoneNames.PlaceOf("RK3566", "TCPU"));
    }

    [Theory]
    [InlineData("zh-Hans", "zh-Hans")]
    [InlineData("en-US\n", "en-US")]
    [InlineData("de-DE", null)]
    [InlineData("", null)]
    public void OnlyALanguageOfTheProgram(string file, string? language)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var choice = new LanguageChoice(folder.FullName);
            Assert.Null(choice.Read());
            File.WriteAllText(Path.Combine(folder.FullName, "language.txt"), file);
            Assert.Equal(language, choice.Read());
            choice.Write("en-US");
            Assert.Equal("en-US", choice.Read());
            choice.Write(null);
            Assert.Null(choice.Read());
        }
        finally { folder.Delete(true); }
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
