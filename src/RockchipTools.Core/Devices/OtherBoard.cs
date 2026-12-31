// SPDX-License-Identifier: GPL-2.0-only
using System.Text.Json;
using System.Text.Json.Nodes;
using RockchipTools.Core.Update;

namespace RockchipTools.Core.Devices;

// state\other-board.json below the program's folder: what the helper did last
// on a board of others, and in which start of Windows. Change is table, plain,
// removed or signing (test signing was turned on, nothing else yet).
public sealed class SetupNote(AppLayout layout)
{
    private string File { get; } = Path.Combine(layout.State, "other-board.json");

    public (string Change, bool Waits)? Read(uint? boot)
    {
        if (UpdateStore.Read(File) is not JsonElement r || !r.TryGetProperty("change", out var c) || c.ValueKind != JsonValueKind.String) return null;
        // Not known: then it is not said to wait, so that nothing waits for ever.
        var then = r.TryGetProperty("boot", out var b) ? b.TryGetInt32OrNull() : null;
        return (c.GetString()!, then is not null && boot is not null && then == (int)boot);
    }

    public void Write(string change, string version, uint? boot)
    {
        Directory.CreateDirectory(layout.State);
        System.IO.File.WriteAllText(File + ".new", new JsonObject { ["change"] = change, ["version"] = version, ["boot"] = boot is uint n ? (int)n : null }.ToJsonString());
        System.IO.File.Move(File + ".new", File, true);
    }

    // Windows counts its starts. Not the clock: such a board may have no battery for one.
    public static uint? BootOf(IRegistry machine) =>
        machine.ReadDword(@"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters", "BootId");
}

// Missing: the firmware does not describe it. Foreign: a driver of others has it.
public enum PartState { Missing, NoDriver, Works, Failed, Foreign }

// FromTable: the GPU or the decoder comes from the table of the driver package.
// Last: SetupNote's change; Waits: with the next restart.
public sealed record OtherBoardStatus(string Name, PartState Gpu, PartState Video, bool FromTable, string? Last, bool Waits)
{
    // What the driver package would refuse, so that it is put right first.
    public bool SecureBoot { get; init; }
    public bool TestSigningOff { get; init; }
    public bool Hibernation { get; init; }
}

// An RK3588 board that is none of ours: what is there, and the driver package's
// install.cmd with or without the GPU table. All checks are the package's own.
public sealed class OtherBoard(Machine machine, AppLayout? layout, IDeviceNodes nodes, IHelperStarter helper, UpdateService updates)
{
    public string SetupPackage { get; init; } = LocalPackage.SetupFolder;

    // Null on every other computer.
    public OtherBoardStatus? Get()
    {
        if (!machine.IsOtherRk3588) return null;
        var gpu = Present("RKCP7410");
        var video = Present("RKCP0381", "RKCP0981");
        var note = layout is null ? null : new SetupNote(layout).Read(SetupNote.BootOf(machine.LocalMachine));
        return new OtherBoardStatus(machine.FullName, StateOf(gpu, "maliwddm"), StateOf(video, "vdpu383"),
            gpu.Concat(video).Any(d => d.Id.EndsWith(@"\9", StringComparison.Ordinal)), note?.Change, note?.Waits ?? false)
        {
            SecureBoot = machine.SecureBoot, TestSigningOff = !machine.TestSigning, Hibernation = machine.Hibernation,
        };
    }

    private List<(string Id, DeviceNode Node)> Present(params string[] hardware) => hardware
        .SelectMany(h => machine.LocalMachine.SubKeyNames($@"{RegistryPaths.Enum}\ACPI\{h}").Select(n => $@"ACPI\{h}\{n}"))
        .Select(id => (Id: id, Node: nodes.Find(id))).Where(d => d.Node is not null).Select(d => (d.Id, d.Node!)).ToList();

    private PartState StateOf(List<(string Id, DeviceNode Node)> devices, string service)
    {
        if (devices.Count == 0) return PartState.Missing;
        var all = devices.Select(d =>
        {
            var has = machine.LocalMachine.ReadString($@"{RegistryPaths.Enum}\{d.Id}", "Service");
            return has is null or "" || d.Node.Problem == 28 ? PartState.NoDriver
                : !has.Equals(service, StringComparison.OrdinalIgnoreCase) ? PartState.Foreign
                : d.Node is { Started: true, Problem: 0 } ? PartState.Works : PartState.Failed;
        }).ToList();
        // Two decoders: the worse one is what there is to say.
        return all.Contains(PartState.Failed) ? PartState.Failed : all.Contains(PartState.NoDriver) ? PartState.NoDriver : all[0];
    }

    // change: "signing" or "hibernation" (UpdateInstaller.PrepareAsync).
    public async Task PrepareAsync(string change, CancellationToken ct)
    {
        Check();
        await using var client = new HelperClient(await helper.StartAsync(ct).ConfigureAwait(false));
        if (await client.PrepareAsync(change).ConfigureAwait(false) is string code) throw new UpdateException(code);
    }

    // table: the firmware has no GPU, so the package's table brings it. The
    // released package, or one on this disk that is as new.
    public async Task<UpdateOutcome> SetUpAsync(bool table, IProgress<UpdateProgress>? progress, CancellationToken ct)
    {
        Check();
        var way = table ? DriverWay.Table : DriverWay.Plain;
        progress?.Report(new UpdateProgress(Products.Drivers, "check", null, true));
        var (version, error) = await updates.NewestDriversAsync(ct).ConfigureAwait(false);
        var here = Folders.Where(f => !table || LocalPackage.HasTable(f)).Select(f => LocalPackage.VersionOf(f, Boards.OtherRk3588)).OfType<ReleaseVersion>().Max();
        if (here is not null && (version is null || here.CompareTo(version) >= 0))
        {
            var outcome = await FromDiskAsync(way, progress, ct).ConfigureAwait(false);
            if (version is null || outcome.Error is not ("no_package" or "package_damaged")) return outcome;
        }
        if (version is null) throw new UpdateException(error ?? "not_in_list");
        return await DownloadAsync(version, way, progress, ct).ConfigureAwait(false);
    }

    // The package's /uninstall, which works from its own record.
    public async Task<UpdateOutcome> RemoveAsync(IProgress<UpdateProgress>? progress, CancellationToken ct)
    {
        Check();
        if (Folders.Any(f => LocalPackage.VersionOf(f, Boards.OtherRk3588) is not null))
        {
            var outcome = await FromDiskAsync(DriverWay.Remove, progress, ct).ConfigureAwait(false);
            if (outcome.Error is not ("no_package" or "package_damaged")) return outcome;
        }
        var (version, error) = await updates.NewestDriversAsync(ct).ConfigureAwait(false);
        return await DownloadAsync(version ?? throw new UpdateException(error ?? "not_in_list"), DriverWay.Remove, progress, ct).ConfigureAwait(false);
    }

    private string[] Folders => layout is null ? [SetupPackage] : [Path.Combine(layout.Packages, Products.Drivers), SetupPackage];

    private void Check()
    {
        if (!machine.IsOtherRk3588) throw new UpdateException("unknown_board");
        if (!helper.IsAvailable) throw new UpdateException("needs_setup");
    }

    private async Task<UpdateOutcome> FromDiskAsync(DriverWay way, IProgress<UpdateProgress>? progress, CancellationToken ct)
    {
        progress?.Report(new UpdateProgress(Products.Drivers, "rights", null, false));
        await using var client = new HelperClient(await helper.StartAsync(ct).ConfigureAwait(false));
        return (await client.RepairAsync(progress, ct, way).ConfigureAwait(false)).Outcome;
    }

    private async Task<UpdateOutcome> DownloadAsync(ReleaseVersion version, DriverWay way, IProgress<UpdateProgress>? progress, CancellationToken ct) =>
        (await updates.InstallAsync(new Dictionary<string, string> { [Products.Drivers] = version.ToString() }, progress, ct, null, way).ConfigureAwait(false)).Items.Single();
}
