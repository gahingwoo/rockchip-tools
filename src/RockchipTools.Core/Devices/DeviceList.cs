// SPDX-License-Identifier: GPL-2.0-only
using RockchipTools.Core.Update;

namespace RockchipTools.Core.Devices;

public enum DeviceState
{
    Works, Off, NoDriver, Error, Starting,
    // They wait for a restart.
    TurnsOff, TurnsOn, Reinstalls, NeedsRestart,
    // The firmware hides it from Windows.
    FirmwareOff,
}

// What Plug and Play says now. Problem: a CM_PROB number, 0 for none.
public sealed record DeviceNode(bool Started, uint Problem);

public interface IDeviceNodes
{
    // Null: the device is not there.
    DeviceNode? Find(string instance);
}

// ConfigFlags of a device below Enum, which Windows reads when it starts the device.
public static class ConfigFlags
{
    public const string Value = "ConfigFlags";
    public const uint Disabled = 0x1, Reinstall = 0x20;
}

public sealed record DriverDevice(
    string Id, string Name, string? Inf, string? Version, string? Date, DeviceRule Rule, uint Flags, DeviceNode? Node)
{
    public bool IsPresent => Node is not null;
    public bool IsGraphics => Rule.Kind == DeviceRules.Graphics;

    // Off now, or with the next restart.
    public bool IsOff => (Flags & ConfigFlags.Disabled) != 0;

    // Set by DriverService only.
    public bool IsHiddenByFirmware { get; init; }

    public DeviceState State => IsHiddenByFirmware ? DeviceState.FirmwareOff : StateOf(Flags, Node);

    private const uint ProblemRestart = 14, ProblemReinstall = 18, ProblemDisabled = 22, ProblemNoDriver = 28;

    public static DeviceState StateOf(uint flags, DeviceNode? node)
    {
        var off = (flags & ConfigFlags.Disabled) != 0;
        var isOff = node?.Problem == ProblemDisabled;
        if (off) return isOff || node is null ? DeviceState.Off : DeviceState.TurnsOff;
        if ((flags & ConfigFlags.Reinstall) != 0) return DeviceState.Reinstalls;
        if (isOff) return DeviceState.TurnsOn;
        return node switch
        {
            null => DeviceState.Error,
            { Problem: ProblemRestart or ProblemReinstall } => DeviceState.NeedsRestart,
            { Problem: ProblemNoDriver } => DeviceState.NoDriver,
            { Problem: not 0 } => DeviceState.Error,
            { Started: false } => DeviceState.Starting,
            _ => DeviceState.Works,
        };
    }

    public bool WaitsForRestart => State is DeviceState.TurnsOff or DeviceState.TurnsOn or DeviceState.Reinstalls or DeviceState.NeedsRestart;
}

public static class DeviceList
{
    // Made by Windows itself or for something plugged in; nothing of ours is there.
    private static readonly string[] Skip = ["HTREE", "ROOT", "SWD", "STORAGE", "DISPLAY", "HID", "SCSI", "BTH", "BTHENUM", "BTHLE", "BTHLEDEVICE", "USBSTOR", "USBPRINT"];

    // The devices with a driver of ours, and the ACPI\RKCP ones without any.
    // Also those that are not there now: their Node is null.
    public static IReadOnlyList<DriverDevice> Read(Machine machine, IDeviceNodes nodes)
    {
        var registry = machine.LocalMachine;
        var drivers = machine.Drivers().ToDictionary(d => d.Oem, StringComparer.OrdinalIgnoreCase);
        var list = new List<DriverDevice>();
        var foreign = machine.DriverBoard == Boards.OtherRk3588;
        foreach (var bus in registry.SubKeyNames(RegistryPaths.Enum).Where(b => !Skip.Contains(b, StringComparer.OrdinalIgnoreCase)))
        {
            foreach (var hardware in registry.SubKeyNames($@"{RegistryPaths.Enum}\{bus}"))
            {
                var rockchip = bus.Equals("ACPI", StringComparison.OrdinalIgnoreCase) && hardware.StartsWith("RKCP", StringComparison.OrdinalIgnoreCase);
                foreach (var n in registry.SubKeyNames($@"{RegistryPaths.Enum}\{bus}\{hardware}"))
                {
                    var id = $@"{bus}\{hardware}\{n}";
                    if (One(registry, drivers, id, rockchip, nodes) is DriverDevice d &&
                        (!foreign || DeviceRules.IsOursOnOtherRk3588(d.Inf))) list.Add(d);
                }
            }
        }
        return list.OrderBy(d => d.IsGraphics ? 0 : 1).ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ThenBy(d => d.Id, StringComparer.OrdinalIgnoreCase).ToList();
    }

    // The same device a moment later, without looking at any other. Null when it
    // has another driver now.
    public static DriverDevice? Again(Machine machine, IDeviceNodes nodes, DriverDevice d)
    {
        var key = $@"{RegistryPaths.Enum}\{d.Id}";
        return machine.LocalMachine.ReadString(key, "Driver") is string driver &&
            machine.LocalMachine.ReadString($@"{InstalledDrivers.Classes}\{driver}", "DriverVersion") == d.Version
            ? d with { Flags = machine.LocalMachine.ReadDword(key, ConfigFlags.Value) ?? 0, Node = NodeOf(machine.LocalMachine, nodes, d.Id) } : null;
    }

    // A device with a driver that has no service, such as one the firmware looks
    // after, is never started by Windows. Without a problem it is as it should be.
    private static DeviceNode? NodeOf(IRegistry registry, IDeviceNodes nodes, string id) =>
        nodes.Find(id) is not { } node ? null
        : node is { Started: false, Problem: 0 } && registry.ReadString($@"{RegistryPaths.Enum}\{id}", "Service") is null or "" ? node with { Started = true }
        : node;

    private static DriverDevice? One(IRegistry registry, Dictionary<string, InstalledDriver> drivers, string id, bool rockchip, IDeviceNodes nodes)
    {
        var key = $@"{RegistryPaths.Enum}\{id}";
        var driver = registry.ReadString(key, "Driver");
        string? inf = null, version = null, date = null, name = null;
        if (driver is { Length: > 0 })
        {
            var cls = $@"{InstalledDrivers.Classes}\{driver}";
            // Windows' own drivers and those of others are none of our business.
            if (registry.ReadString(cls, "InfPath") is not string oem || !drivers.TryGetValue(oem, out var d) ||
                !(d.IsForRockchip || DeviceRules.Knows(d.Inf))) return null;
            inf = d.Inf;
            version = registry.ReadString(cls, "DriverVersion") ?? d.Ver?.ToString();
            date = d.Ver?.Date.ToString("yyyy-MM-dd");
            name = registry.ReadString(cls, "DriverDesc");
        }
        else if (!rockchip) return null;
        // "@oem12.inf,%name%;Mali-G52" is the name after the semicolon.
        string? Plain(string value) => registry.ReadString(key, value) is { Length: > 0 } s ? s[(s.LastIndexOf(';') + 1)..] : null;
        return new DriverDevice(id, Plain("FriendlyName") ?? Plain("DeviceDesc") ?? name ?? id, inf, version, date,
            DeviceRules.Of(inf, registry.ReadString(key, "ClassGUID"), id), registry.ReadDword(key, ConfigFlags.Value) ?? 0, NodeOf(registry, nodes, id));
    }
}
