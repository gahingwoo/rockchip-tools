// SPDX-License-Identifier: GPL-2.0-only
using RockchipTools.Core.Devices;
using RockchipTools.Core.Update;

namespace RockchipTools.Core.Tests;

// A board with firmware built from edk2-rk3576 that is none of our five.
public sealed class OtherBoardTests : IDisposable
{
    private static readonly byte[] Gpu = Rig.Inf("gpu", "12/20/2026", "3.0.0.2");
    private readonly DeviceRig _devices = new();
    private Rig Rig => _devices.Rig;

    public OtherBoardTests()
    {
        Rig.Registry.SetString(RegistryPaths.Bios, "SystemProductName", "Some Board");
        Rig.AnyRk3576 = true;
    }

    private void Publish(string version, string board) => Rig.Release(Products.DriverRepo, version, false,
        ($"rockchip-drivers-arm64-{version}.zip", Rig.DriverZipFor(board, version, ("maliwddm", Gpu))));

    private static UpdateItem Item(UpdateOverview o, string id) => o.Items.Single(i => i.Id == id);
    private static Dictionary<string, string> Drivers(string version) => new() { [Products.Drivers] = version };
    private string[] Installs => Rig.Runner.Calls.Where(c => c.Contains("/online")).ToArray();

    [Fact]
    public async Task WhileItIsClosedNothingIsDifferent()
    {
        Rig.AnyRk3576 = false;
        Publish("1.0.0", "rk3576");
        Assert.Equal((null, null, false, false), (Rig.Machine.DriverBoard, Rig.Machine.Soc, Rig.Machine.HasNpu, Rig.Machine.HasWifiFix));
        var o = await Rig.Service().GetAsync(CheckMode.Now, default);
        Assert.Equal(new[] { "app", "drivers" }, o.Items.Select(i => i.Id));
        Assert.Equal((UpdateStatus.Unknown, "unknown_board"), (Item(o, "drivers").Status, Item(o, "drivers").Note));
        // Not even when it is asked for, although the helper would.
        var r = await Rig.Service().InstallAsync(Drivers("1.0.0"), null, default);
        Assert.Equal("unknown_board", Assert.Single(r.Items).Error);
        Assert.Null(Rig.Helper.Server);
        Assert.Same(DeviceOverview.Empty, _devices.Service().Get());
        var e = await Assert.ThrowsAsync<UpdateException>(() => _devices.Service().ReinstallAsync([DeviceRig.Gpu], null, default));
        Assert.Equal("unknown_board", e.Code);
    }

    [Fact]
    public async Task OpenItGetsTheDriversOfTheChip()
    {
        Publish("1.0.0", "rk3576");
        Assert.Equal((Boards.OtherRk3576, "RK3576", true, false), (Rig.Machine.DriverBoard, Rig.Machine.Soc, Rig.Machine.HasNpu, Rig.Machine.HasWifiFix));
        Assert.Null(Rig.Machine.Board);
        var s = Rig.Service();
        var o = await s.GetAsync(CheckMode.Now, default);
        // No firmware: nobody here knows which it has.
        Assert.Equal(new[] { "app", "drivers", "graphics", "npu", "charsiu" }, o.Items.Select(i => i.Id));
        Assert.Equal((UpdateStatus.Available, "1.0.0", null), (Item(o, "drivers").Status, Item(o, "drivers").Available, Item(o, "drivers").Note));
        Assert.Single(Assert.Single((await s.PreviewAsync(["drivers"], default)).Items).Drivers);
        var r = await s.InstallAsync(Drivers("1.0.0"), null, default);
        Assert.Null(Assert.Single(r.Items).Error);
        Assert.Contains("install.cmd\" /online rk3576\"", Assert.Single(Installs));
        Assert.Equal(DeviceRig.Gpu, _devices.Service().Get().Devices[0].Id);
    }

    [Fact]
    public async Task APackageFromBeforeIsNeitherOfferedNorInstalled()
    {
        Publish("0.9.3", "tspi3m");
        var s = Rig.Service();
        var d = Item(await s.GetAsync(CheckMode.Now, default), "drivers");
        Assert.Equal((UpdateStatus.Unknown, null, "no_board_in_package"), (d.Status, d.Available, d.Note));
        var e = await Assert.ThrowsAsync<UpdateException>(() => s.PreviewAsync(["drivers"], default));
        Assert.Equal("no_board_in_package", e.Code);
        var r = await s.InstallAsync(Drivers("0.9.3"), null, default);
        Assert.Equal("no_board_in_package", Assert.Single(r.Items).Error);
        Assert.Null(Rig.Helper.Server);
        // Not downloaded, and what it lacks is remembered, also without a network.
        Assert.DoesNotContain(Rig.Net.Requests, q => q.Url.EndsWith(".zip", StringComparison.Ordinal) && q.From is null);
        Rig.Net.Requests.Clear();
        Assert.Equal("no_board_in_package", Item(await Rig.Service().GetAsync(CheckMode.Cached, default), "drivers").Note);
        Assert.Empty(Rig.Net.Requests);
        // A newer release has it.
        Publish("1.0.0", "rk3576");
        d = Item(await s.GetAsync(CheckMode.Now, default), "drivers");
        Assert.Equal((UpdateStatus.Available, "1.0.0", null), (d.Status, d.Available, d.Note));
    }

    // It cannot be said yet whether the package knows the board.
    [Fact]
    public async Task APackageThatCannotBeReadIsNotOffered()
    {
        Publish("1.0.0", "rk3576");
        Rig.Net.Files.Remove(Rig.Net.Files.Keys.Single(k => k.EndsWith(".zip", StringComparison.Ordinal)));
        Assert.Equal(UpdateStatus.Unknown, Item(await Rig.Service().GetAsync(CheckMode.Now, default), "drivers").Status);
        Assert.NotNull(Assert.Single((await Rig.Service().InstallAsync(Drivers("1.0.0"), null, default)).Items).Error);
        Assert.Empty(Installs);
    }

    [Fact]
    public async Task ReinstallTakesOnlyAPackageThatKnowsTheBoard()
    {
        var kept = Path.Combine(Rig.Layout.Packages, "drivers");
        Unpack(Rig.DriverZip("0.9.3", ("maliwddm", Gpu)), kept);
        Publish("0.9.3", "tspi3m");
        var e = await Assert.ThrowsAsync<UpdateException>(() => _devices.Service().ReinstallAsync([DeviceRig.Gpu], null, default));
        Assert.Equal("no_board_in_package", e.Code);
        Assert.Empty(Installs);
        Assert.Equal(0u, _devices.Flags(DeviceRig.Gpu));
        Directory.Delete(kept, true);
        Unpack(Rig.DriverZipFor("rk3576", "1.0.0", ("maliwddm", Gpu)), kept);
        await _devices.Service().ReinstallAsync([DeviceRig.Gpu], null, default);
        Assert.Contains("install.cmd\" /online rk3576\"", Assert.Single(Installs));
        Assert.Equal(ConfigFlags.Reinstall, _devices.Flags(DeviceRig.Gpu));
    }

    [Fact]
    public void TheOtherChipsStayWhatTheyWere()
    {
        // With both devices known to this Windows it is an RK3588, as before.
        Rig.Registry.SetString(RegistryPaths.Enum + @"\ACPI\rkcp7410\0", "DeviceDesc", "x");
        Assert.Equal((Boards.OtherRk3588, "RK3588", true), (Rig.Machine.DriverBoard, Rig.Machine.Soc, Rig.Machine.HasWifiFix));
        Rig.AnyRk3576 = false;
        Assert.Equal(Boards.OtherRk3588, Rig.Machine.DriverBoard);
        Rig.Registry.SetString(RegistryPaths.Bios, "SystemProductName", "Radxa ROCK 4D");
        Assert.Equal(("rock4d", "RK3576", false), (Rig.Machine.DriverBoard, Rig.Machine.Soc, Rig.Machine.HasWifiFix));
    }

    private static void Unpack(byte[] zip, string folder)
    {
        using var z = new System.IO.Compression.ZipArchive(new MemoryStream(zip));
        foreach (var e in z.Entries)
        {
            var file = Path.Combine(folder, e.FullName[(e.FullName.IndexOf('/') + 1)..]);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            using var to = File.Create(file);
            using var from = e.Open();
            from.CopyTo(to);
        }
    }

    public void Dispose() => _devices.Dispose();
}
