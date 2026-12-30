// SPDX-License-Identifier: GPL-2.0-only
using RockchipTools.Core.Update;
using RockchipTools.Core.ViewModels;

namespace RockchipTools.Core.Tests;

public sealed class VulkanTests
{
    private const string Gpu = @"ACPI\RKCP7410\0";
    private const string Parameters = RegistryPaths.Enum + @"\" + Gpu + @"\Device Parameters";

    private static Rig Board(string product, bool driver = true)
    {
        var rig = new Rig(product, "v1.1");
        if (product.Contains("4M") || product == "ROCK 5B") rig.Registry.SetString(RegistryPaths.Enum + @"\" + Gpu, "Service", "maliwddm");
        if (driver) rig.Registry.SetString(RegistryPaths.Services + @"\maliwddm\Enum", "0", Gpu);
        rig.Registry.SetString(RegistryPaths.CurrentVersion, "CurrentBuildNumber", "26200");
        return rig;
    }

    [Theory]
    [InlineData("JLCLab (LCKFB) TaishanPi 4M")]
    [InlineData("ROCK 5B")]
    public async Task TheHelperSwitchesIt(string product)
    {
        using var rig = Board(product);
        var vulkan = new VulkanSwitch(rig.Machine, Path.Combine(rig.Root, "vulkan-1.dll"));
        Assert.Equal(new VulkanState(false, false), vulkan.Get());
        File.WriteAllText(Path.Combine(rig.Root, "vulkan-1.dll"), "");
        foreach (var on in new[] { true, false })
        {
            await using var client = new HelperClient(await rig.Helper.StartAsync(default));
            Assert.Null(await client.VulkanAsync(on));
            Assert.Equal(on ? 1u : 0u, rig.Registry.ReadDword(Parameters, "G610Vulkan"));
            Assert.Equal(new VulkanState(on, true), vulkan.Get());
        }
        rig.Registry.DenyWrite = true;
        Assert.Equal("change_failed", new VulkanSwitch(rig.Machine).Set(true));
    }

    [Theory]
    [InlineData("JLCLab (LCKFB) TaishanPi 3M", true)]
    [InlineData("ArmSoM CM5-IO", true)]
    [InlineData("JLCLab (LCKFB) TaishanPi 4M", false)]
    [InlineData("Some laptop", true)]
    public void ItIsNotThereElsewhere(string product, bool driver)
    {
        using var rig = Board(product, driver);
        Assert.Null(new VulkanSwitch(rig.Machine).Get());
        Assert.Equal("not_allowed", new VulkanSwitch(rig.Machine).Set(true));
        Assert.Null(rig.Registry.ReadDword(Parameters, "G610Vulkan"));
    }

    private sealed class Texts : IUpdateTexts { public string Get(string key) => key; }

    [Fact]
    public async Task TheSwitchAsksForARestartOrGoesBack()
    {
        var backend = new FakeBackend { Vulkan = new VulkanState(false, false) };
        var page = new VulkanViewModel(backend, new Texts());
        Assert.False(page.IsShown);
        await page.LoadAsync();
        Assert.Equal((true, false, true), (page.IsShown, page.IsOn, page.LacksRuntime));
        backend.VulkanError = "rights_refused";
        await page.SetAsync(true);
        Assert.Equal((false, false, "Error_rights_refused"), (page.IsOn, page.NeedsRestart, page.Result));
        backend.VulkanError = null;
        await page.SetAsync(true);
        Assert.Equal((true, true, false), (page.IsOn, page.NeedsRestart, page.HasResult));
        Assert.Equal(2, backend.Calls.Count);
    }
}
