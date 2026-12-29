// SPDX-License-Identifier: GPL-2.0-only
using RockchipTools.Core.Update;

namespace RockchipTools.Core.Devices;

// GraphicsOff: why and since when, when the graphics adapter is off or goes
// off with the next restart.
public sealed record DeviceOverview(IReadOnlyList<DriverDevice> Devices, GraphicsOff? GraphicsOff)
{
    public static readonly DeviceOverview Empty = new([], null);
}

// Everything the Drivers page does, as the normal user.
public sealed class DriverService(Machine machine, AppLayout? layout, IDeviceNodes nodes, IHelperStarter helper, UpdateService updates)
{
    // A package on the disk that is worth asking the helper for.
    public string SetupPackage { get; init; } = LocalPackage.SetupFolder;

    public DeviceOverview Get()
    {
        // On a computer that is no board of ours nothing is looked for.
        if (machine.DriverBoard is null) return DeviceOverview.Empty;
        var devices = WithHidden(DeviceList.Read(machine, nodes));
        var gpu = devices.FirstOrDefault(d => d.IsGraphics);
        if (gpu is { IsHiddenByFirmware: true }) return new DeviceOverview(devices, new GraphicsOff("firmware", null, gpu.Version, default));
        if (gpu is not { IsOff: true }) return new DeviceOverview(devices, null);
        var known = layout is null ? null : new GuardStore(layout).Read().Off;
        return new DeviceOverview(devices, known ?? new GraphicsOff("user", null, gpu.Version, default));
    }

    // The devices that are there, and those the firmware menu has switched off:
    // they are soldered on, Windows had them once and does not see them now. One
    // that has another number since a firmware update is still there as its kind.
    private List<DriverDevice> WithHidden(IReadOnlyList<DriverDevice> all)
    {
        var there = all.Where(d => d.IsPresent).ToList();
        // Another RK3588 board may run a firmware without such a menu.
        if (machine.Soc != "RK3576" && machine.Board?.Soc != "RK3588") return there;
        var hidden = all.Where(d => !d.IsPresent && d.Id.StartsWith(@"ACPI\RKCP", StringComparison.OrdinalIgnoreCase) &&
                DeviceRules.HasFirmwareSwitch(d.Inf) && !there.Any(t => IsSame(t, d)))
            .DistinctBy(d => d.Inf, StringComparer.OrdinalIgnoreCase).Select(d => d with { IsHiddenByFirmware = true }).ToList();
        return all.Select(d => d.IsPresent ? d : hidden.FirstOrDefault(h => h.Id == d.Id)).OfType<DriverDevice>().ToList();

        static bool IsSame(DriverDevice a, DriverDevice b) => a.Rule.Kind == b.Rule.Kind &&
            (a.Rule.Kind != "video" || string.Equals(a.Inf, b.Inf, StringComparison.OrdinalIgnoreCase));
    }

    public async Task ChangeAsync(string id, bool on, CancellationToken ct)
    {
        if (machine.DriverBoard is null) throw new UpdateException("unknown_board");
        await using var client = new HelperClient(await helper.StartAsync(ct).ConfigureAwait(false));
        if (await client.DevicesAsync(on ? DeviceChanger.On : DeviceChanger.Off, [id]).ConfigureAwait(false) is string code)
            throw new UpdateException(code, id);
    }

    // What "Reinstall all" takes. What the user turned off stays off; what the
    // guard turned off gets its driver again and is tried again.
    public static IReadOnlyList<string> AllOf(DeviceOverview o) => o.Devices
        .Where(d => d.Rule.Reinstall && !d.IsHiddenByFirmware && (!d.IsOff || (d.IsGraphics && o.GraphicsOff?.By == "guard"))).Select(d => d.Id).ToList();

    // The package on this disk, or without one the released one; then the
    // devices are marked, so that Windows installs them with the next restart.
    public async Task ReinstallAsync(IReadOnlyList<string> ids, IProgress<UpdateProgress>? progress, CancellationToken ct)
    {
        if (machine.DriverBoard is not string board) throw new UpdateException("unknown_board");
        if (!helper.IsAvailable) throw new UpdateException("needs_setup");
        if (ids.Count == 0) throw new UpdateException("bad_device");
        string? code = null;
        async Task Mark(HelperClient client) => code = await client.DevicesAsync(DeviceChanger.Reinstall, ids).ConfigureAwait(false);

        var folders = layout is null ? [SetupPackage] : new[] { Path.Combine(layout.Packages, Products.Drivers), SetupPackage };
        string? local = "no_package";
        if (folders.Any(f => LocalPackage.VersionOf(f, board) is not null))
        {
            progress?.Report(new UpdateProgress(Products.Drivers, "rights", null, false));
            await using var client = new HelperClient(await helper.StartAsync(ct).ConfigureAwait(false));
            var (outcome, _) = await client.RepairAsync(progress, ct).ConfigureAwait(false);
            local = outcome.Error;
            if (local is null) await Mark(client).ConfigureAwait(false);
            // Any other failure would come again with the same files.
            else if (local is not ("no_package" or "package_damaged")) throw new UpdateException(local);
        }
        if (local is not null)
        {
            var o = await updates.GetAsync(CheckMode.Now, ct).ConfigureAwait(false);
            var item = o.Items.FirstOrDefault(i => i.Id == Products.Drivers);
            if (item is { Note: "no_board_in_package" }) throw new UpdateException("no_board_in_package");
            if (item?.Available is not string version)
                throw new UpdateException(o.Error is null or "part_offline" or "offline" ? local : o.Error);
            var r = await updates.InstallAsync(new Dictionary<string, string> { [Products.Drivers] = version }, progress, ct, Mark).ConfigureAwait(false);
            if (r.Items.FirstOrDefault(i => i.Error is not null)?.Error is string e) throw new UpdateException(e == "offline" ? local : e);
        }
        if (code is not null) throw new UpdateException(code);
    }
}
