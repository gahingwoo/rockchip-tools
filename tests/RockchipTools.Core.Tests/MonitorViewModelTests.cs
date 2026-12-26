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
        Assert.True(vm.IsMissing);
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
