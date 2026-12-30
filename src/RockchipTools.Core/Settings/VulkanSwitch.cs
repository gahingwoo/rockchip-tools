// SPDX-License-Identifier: GPL-2.0-only
using RockchipTools.Core.Update;

namespace RockchipTools.Core;

// HasRuntime: Windows has the vulkan-1.dll programs load.
public sealed record VulkanState(bool On, bool HasRuntime);

// The setting gpu.vulkan of data/settings.json, the one the window shows.
// RK3588 only, and only with our graphics driver on the GPU.
public sealed class VulkanSwitch(Machine machine, string? runtimeFile = null)
{
    private const string Id = "gpu.vulkan";

    private readonly SettingsService _settings = new(SettingsFile.LoadEmbedded(), machine.LocalMachine,
        new RegistryDeviceLocator(machine.LocalMachine), new RegistrySystemInfo(machine.LocalMachine, machine.Soc?.ToLowerInvariant()));

    // Null: there is nothing to switch on this computer.
    public VulkanState? Get()
    {
        if (machine.Soc != "RK3588" || new RegistryDeviceLocator(machine.LocalMachine).FindDeviceInstance("maliwddm") is null) return null;
        return new VulkanState(_settings.Get(Id)["current"]?.GetValue<long>() == 1, runtimeFile is null || File.Exists(runtimeFile));
    }

    // As administrator; the driver reads it when it starts. Null when it is done, else a code.
    public string? Set(bool on)
    {
        if (Get() is null) return "not_allowed";
        try { _settings.Set(Id, on ? "1" : "0"); return null; }
        catch (RkException) { return "change_failed"; }
    }
}
