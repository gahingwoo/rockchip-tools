// SPDX-License-Identifier: GPL-2.0-only
namespace RockchipTools.Core.Devices;

// What may be done with the device of a driver. Warn names a text for the
// question before it is turned off, or null.
public sealed record DeviceRule(string Kind, bool TurnOff, bool Reinstall, string? Warn = null);

// By the name of the INF. A driver that is not here can not be turned off:
// Windows may need it to start, or other devices hang from it.
public static class DeviceRules
{
    public const string Graphics = "graphics";

    private static readonly DeviceRule Unknown = new("other", false, true);

    private static readonly Dictionary<string, DeviceRule> All = new(StringComparer.OrdinalIgnoreCase)
    {
        ["maliwddm"] = new(Graphics, true, true, "graphics"),
        ["rknpu"] = new("npu", true, true),
        ["rknpumcdm"] = new("npu", true, true),
        ["vdpu383"] = new("video", true, true),
        ["rkvenc"] = new("video", true, true),
        ["rk3xhdmirx"] = new("video", true, true),
        ["csaudiork3x"] = new("audio", true, true),
        ["es8323"] = new("audio", true, true),
        ["rk809codec"] = new("audio", true, true),
        ["gt9271"] = new("touch", true, true),
        ["ft5x06"] = new("touch", true, true),
        ["rkled"] = new("other", true, true),
        ["rkeeprom"] = new("other", true, true),
        ["rk3xspi"] = new("other", true, true),
        ["rk3xuart"] = new("other", true, true),

        ["dwc_eqos"] = new("network", true, true, "network"),
        ["dwc_eqos10"] = new("network", true, true, "network"),
        ["bcmwlwdi"] = new("network", true, true, "network"),
        ["bcmwlwifi"] = new("network", true, true, "network"),
        ["rtw8852bewifi"] = new("network", true, true, "network"),
        ["bcm4345bt"] = new("bluetooth", true, true, "bluetooth"),
        ["rtkbtusb"] = new("bluetooth", true, true, "bluetooth"),

        // Windows may run from these. A disk whose driver is not installed to
        // its end does not start Windows, so they are never marked. The
        // package's own script brings them to a newer version in its way.
        ["dwcsdhc"] = new("storage", false, false),
        ["dwcmshc"] = new("storage", false, false),
        ["rk3xnvme"] = new("storage", false, false),
        ["rk3xnvme11"] = new("storage", false, false),
        ["rkcp0d20-ehci"] = new("usb", false, false),
        ["rkohci"] = new("usb", false, false),
        ["usbehci_nointerlocked"] = new("usb", false, false),

        // Ours too, although their INF names no ACPI\RKCP device.
        ["rk3576-null"] = new("other", false, true),
        ["pl330dma"] = new("other", false, true),
    };

    // Whatever the INF is called: disks and their controllers, USB, SD.
    private static readonly string[] NeverClasses =
    [
        "{4d36e967-e325-11ce-bfc1-08002be10318}", "{4d36e97b-e325-11ce-bfc1-08002be10318}", "{4d36e96a-e325-11ce-bfc1-08002be10318}",
        "{36fc9e60-c465-11cf-8056-444553540000}", "{a0a588a4-c46f-4b37-b7ea-c82fe89870c6}",
    ];

    // The devices of the graphics chips, also when they have no driver.
    private static readonly string[] GraphicsIds = [@"ACPI\RKCP7402\", @"ACPI\RKCP6402\", @"ACPI\RKCP7410\"];

    // What the firmware menu of the RK3576 boards and the TaishanPi 4M can hide from Windows.
    private static readonly string[] InFirmwareMenu = ["maliwddm", "rknpu", "rknpumcdm", "vdpu383", "rkvenc"];

    public static bool HasFirmwareSwitch(string? inf) =>
        Path.GetFileNameWithoutExtension(inf) is string name && InFirmwareMenu.Contains(name, StringComparer.OrdinalIgnoreCase);

    // What our package installs on another RK3588 board (its boards\rk3588.txt).
    // The rest there comes from somebody else and is never touched, although
    // some of those INFs have the same names as ours.
    private static readonly string[] OnOtherRk3588 = ["maliwddm", "vdpu383", "rknpu", "rknpumcdm", "rkcp0d20-ehci", "rkohci"];

    public static bool IsOursOnOtherRk3588(string? inf) =>
        Path.GetFileNameWithoutExtension(inf) is string name && OnOtherRk3588.Contains(name, StringComparer.OrdinalIgnoreCase);

    public static bool Knows(string inf) => All.ContainsKey(Path.GetFileNameWithoutExtension(inf));

    // inf: null for a device without a driver, which can only get one.
    public static DeviceRule Of(string? inf, string? classId, string instance)
    {
        if (inf is null) return GraphicsIds.Any(g => instance.StartsWith(g, StringComparison.OrdinalIgnoreCase))
            ? new(Graphics, false, true) : Unknown;
        var rule = All.GetValueOrDefault(Path.GetFileNameWithoutExtension(inf), Unknown);
        return classId is not null && NeverClasses.Contains(classId, StringComparer.OrdinalIgnoreCase)
            ? rule with { TurnOff = false, Reinstall = false } : rule;
    }
}
