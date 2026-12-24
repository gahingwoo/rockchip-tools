// SPDX-License-Identifier: GPL-2.0-only
using System.Collections.Generic;
using System.Threading.Tasks;
using RockchipTools.Core;
using RockchipTools.Core.ViewModels;
using Xunit;

namespace RockchipTools.Core.Tests;

public class HardwareViewModelTests
{
    private static SettingInfo Bool(string id, string? value, string def = "false", bool restart = false) =>
        new(id, "bool", value, def, new List<string>(), restart, new List<string>());

    private static SettingInfo Enum(string id, string? value, string def, params string[] choices) =>
        new(id, "enum", value, def, new List<string>(choices), true, new List<string>());

    [Fact]
    public async Task Load_FillsItemsInOrder()
    {
        var backend = new FakeBackend();
        backend.Settings = new List<SettingInfo>
        {
            Bool("monitor_widget", "true", "true"),
            Enum("fan_mode", "quiet", "balanced", "performance", "balanced", "quiet"),
        };
        var vm = new HardwareViewModel(backend);

        await vm.LoadAsync();

        Assert.Equal(2, vm.Items.Count);
        Assert.Equal("monitor_widget", vm.Items[0].Id);
        Assert.True(vm.Items[0].IsBool);
        Assert.True(vm.Items[0].IsOn);
        Assert.True(vm.Items[1].IsEnum);
        Assert.Equal("quiet", vm.Items[1].CurrentChoice);
        Assert.Equal(3, vm.Items[1].Choices.Count);
        Assert.True(vm.Items[1].RestartNeeded);
        Assert.False(vm.IsEmpty);
        Assert.False(vm.IsBusy);
        Assert.Null(vm.ErrorCode);
        Assert.Contains("settings list", backend.Calls);
    }

    [Fact]
    public async Task UnknownValue_FallsBackToDefault()
    {
        var backend = new FakeBackend();
        backend.Settings = new List<SettingInfo>
        {
            Bool("touch_swap_xy", null, "true"),
            Enum("fan_mode", null, "balanced", "balanced", "quiet"),
        };
        var vm = new HardwareViewModel(backend);

        await vm.LoadAsync();

        Assert.True(vm.Items[0].IsOn);
        Assert.Equal("balanced", vm.Items[1].CurrentChoice);
    }

    [Fact]
    public async Task Load_NoSettings_IsEmpty()
    {
        var backend = new FakeBackend();
        backend.Settings = new List<SettingInfo>();
        var vm = new HardwareViewModel(backend);

        await vm.LoadAsync();

        Assert.Empty(vm.Items);
        Assert.True(vm.IsEmpty);
    }

    [Fact]
    public async Task Set_CallsBackendThenReloads()
    {
        var backend = new FakeBackend();
        backend.Settings = new List<SettingInfo> { Enum("fan_mode", "balanced", "balanced", "balanced", "quiet") };
        var vm = new HardwareViewModel(backend);
        await vm.LoadAsync();

        await vm.SetAsync("fan_mode", "quiet");

        int set = backend.Calls.IndexOf("settings set fan_mode quiet");
        Assert.True(set >= 0);
        Assert.Equal("settings list", backend.Calls[backend.Calls.Count - 1]);
        Assert.True(backend.Calls.Count - 1 > set);
        Assert.Single(vm.Items);
        Assert.Null(vm.ErrorCode);
    }

    [Fact]
    public async Task SetBool_SendsTrueOrFalse()
    {
        var backend = new FakeBackend();
        backend.Settings = new List<SettingInfo> { Bool("monitor_widget", "true", "true") };
        var vm = new HardwareViewModel(backend);

        await vm.SetBoolAsync("monitor_widget", false);

        Assert.Contains("settings set monitor_widget false", backend.Calls);
    }

    [Fact]
    public async Task Failure_SetsErrorCodeAndKeepsItems()
    {
        var backend = new FakeBackend();
        backend.Settings = new List<SettingInfo> { Bool("monitor_widget", "true", "true") };
        var vm = new HardwareViewModel(backend);
        await vm.LoadAsync();

        backend.FailWith = new BackendError("helper_refused", "refused");
        await vm.SetAsync("monitor_widget", "false");

        Assert.Equal("helper_refused", vm.ErrorCode);
        Assert.Single(vm.Items);
        Assert.False(vm.IsBusy);
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("true", true)]
    [InlineData("True", true)]
    [InlineData("on", true)]
    [InlineData("0", false)]
    [InlineData("false", false)]
    [InlineData(null, false)]
    public void IsTrue_Parses(string? text, bool expected)
    {
        Assert.Equal(expected, HardwareViewModel.IsTrue(text));
    }
}
