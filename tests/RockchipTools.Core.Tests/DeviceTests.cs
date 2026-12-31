// SPDX-License-Identifier: GPL-2.0-only
using System.Buffers.Binary;
using System.Text;
using RockchipTools.Core.Devices;
using RockchipTools.Core.Testing;
using RockchipTools.Core.Update;
using RockchipTools.Core.ViewModels;

namespace RockchipTools.Core.Tests;

internal sealed class FakeNodes : IDeviceNodes
{
    public Dictionary<string, DeviceNode> All { get; } = new(StringComparer.OrdinalIgnoreCase);
    public DeviceNode? Find(string instance) => All.GetValueOrDefault(instance);
}

// The devices of a made-up TaishanPi 3M; the task of the helper runs in this process.
internal sealed class DeviceRig : IDisposable
{
    public const string Gpu = @"ACPI\RKCP7402\0", Net = @"ACPI\RKCP6543\0", Disk = @"ACPI\RKCP0D40\0", Bus = @"ACPI\RKCP3001\0", Bare = @"ACPI\RKCP0383\0";

    public Rig Rig { get; } = new();
    public FakeNodes Nodes { get; } = new();
    public GuardStore Guard { get; }
    public DeviceChanger Changer { get; }
    public bool TaskRuns { get; set; } = true;
    private int _made;

    public DeviceRig()
    {
        Guard = new GuardStore(Rig.Layout);
        Changer = new DeviceChanger(Rig.HelperMachine, Nodes, Rig.Layout, Rig.Runner, Path.Combine(Rig.Root, "Windows"), @"C:\x\rktool-helper.exe", Guard, _ => { })
        {
            Patience = TimeSpan.FromMilliseconds(60), Pause = TimeSpan.FromMilliseconds(10),
        };
        Rig.Devices = Changer;
        Rig.Runner.OnRun = (file, args, _) =>
        {
            if (file.EndsWith("schtasks.exe") && args.StartsWith("/run ") && TaskRuns) Changer.Apply();
            return 0;
        };
        Add(Gpu, "maliwddm.inf", "ACPI\\RKCP7402");
        Add(Net, "dwc_eqos.inf", "ACPI\\RKCP6543");
        Add(Disk, "dwcsdhc.inf", "ACPI\\RKCP0D40", "{4d36e97b-e325-11ce-bfc1-08002be10318}");
        Add(Bus, "rk3xi2c.inf", "ACPI\\RKCP3001");
        Add(@"PCI\VEN_1234\1", "printer.inf", "PCI\\VEN_1234");
        Add(@"SD\VID_02D0&PID_A9BF&FN_1\1", "bcmwlwifi.inf", "SD\\VID_02D0");
        Rig.Registry.SetString($@"{RegistryPaths.Enum}\{Bare}", "DeviceDesc", "x");
        Nodes.All[Bare] = new DeviceNode(false, 28);
    }

    public void Add(string id, string inf, string hardware, string classId = "{c}")
    {
        var n = 20 + _made++;
        Rig.Driver($"oem{n}.inf", inf, Encoding.ASCII.GetBytes($"[Version]\nDriverVer = 12/20/2026,1.0.0.{n}\n[M]\n%x% = y, {hardware}\n"));
        var number = n.ToString().PadLeft(4, '0');
        Rig.Registry.SetString($@"{InstalledDrivers.Classes}\{{c}}\{number}", "DriverVersion", "1.0.0." + n);
        var key = $@"{RegistryPaths.Enum}\{id}";
        Rig.Registry.SetString(key, "Driver", $@"{{c}}\{number}");
        Rig.Registry.SetString(key, "ClassGUID", classId);
        Rig.Registry.SetString(key, "DeviceDesc", $"@oem{n}.inf,%x%;Name of {inf}");
        Nodes.All[id] = new DeviceNode(true, 0);
    }

    public uint Flags(string id) => Rig.Registry.ReadDword($@"{RegistryPaths.Enum}\{id}", "ConfigFlags") ?? 0;
    public IReadOnlyList<DriverDevice> List() => DeviceList.Read(Rig.Machine, Nodes);
    public DriverDevice One(string id) => List().Single(d => d.Id == id);

    public DriverService Service(UpdateService? updates = null) => new(Rig.Machine, Rig.Layout, Nodes, Rig.Helper, updates ?? Rig.Service())
    {
        SetupPackage = Path.Combine(Rig.Root, "ProgramData", "drivers"),
    };

    public void Dispose() => Rig.Dispose();
}

public sealed class DeviceTests : IDisposable
{
    private readonly DeviceRig _rig = new();

    [Fact]
    public void OnlyOurDevicesAreListed()
    {
        var list = _rig.List();
        Assert.Equal(DeviceRig.Gpu, list[0].Id);
        Assert.Equal("Name of maliwddm.inf", list[0].Name);
        Assert.Equal(6, list.Count);
        Assert.DoesNotContain(list, d => d.Id.StartsWith("PCI"));
        Assert.Equal(DeviceState.NoDriver, _rig.One(DeviceRig.Bare).State);
    }

    [Fact]
    public void ADeviceIsReadAgainUntilItsDriverIsAnother()
    {
        var d = _rig.One(DeviceRig.Gpu);
        _rig.Rig.Registry.SetDword($@"{RegistryPaths.Enum}\{DeviceRig.Gpu}", "ConfigFlags", 1);
        Assert.True(DeviceList.Again(_rig.Rig.Machine, _rig.Nodes, d)!.IsOff);
        _rig.Rig.Registry.SetString($@"{InstalledDrivers.Classes}\{{c}}\0020", "DriverVersion", "9.9.9.9");
        Assert.Null(DeviceList.Again(_rig.Rig.Machine, _rig.Nodes, d));
        Assert.Equal("9.9.9.9", _rig.One(DeviceRig.Gpu).Version);
    }

    [Fact]
    public void ADriverWithoutAServiceIsNeverStarted()
    {
        _rig.Nodes.All[DeviceRig.Bus] = new DeviceNode(false, 0);
        Assert.Equal(DeviceState.Works, _rig.One(DeviceRig.Bus).State);
        _rig.Rig.Registry.SetString($@"{RegistryPaths.Enum}\{DeviceRig.Bus}", "Service", "rk3xi2c");
        Assert.Equal(DeviceState.Starting, _rig.One(DeviceRig.Bus).State);
    }

    [Theory]
    [InlineData("maliwddm.inf", true, true)]
    [InlineData("dwc_eqos.inf", true, true)]
    [InlineData("dwcsdhc.inf", false, false)]
    [InlineData("dwcmshc.inf", false, false)]
    [InlineData("rk3xnvme11.inf", false, false)]
    [InlineData("rkcp0d20-ehci.inf", false, false)]
    [InlineData("rkohci.inf", false, false)]
    [InlineData("rk3xgpio.inf", false, true)]
    [InlineData("rk3xi2c.inf", false, true)]
    [InlineData("rk3576-null.inf", false, true)]
    [InlineData("rkusbcpd.inf", false, true)]
    [InlineData("rk3xi2sbus.inf", false, true)]
    [InlineData("something-new.inf", false, true)]
    public void WhatWindowsNeedsStays(string inf, bool off, bool reinstall)
    {
        var rule = DeviceRules.Of(inf, null, @"ACPI\RKCP1234\0");
        Assert.Equal((off, reinstall), (rule.TurnOff, rule.Reinstall));
    }

    [Fact]
    public void TheClassOfADiskGoesBeforeTheNameOfTheDriver() =>
        Assert.False(DeviceRules.Of("rknpu.inf", "{4D36E97B-E325-11CE-BFC1-08002BE10318}", "x").TurnOff);

    [Fact]
    public void NetworkAndBluetoothComeWithAWarning()
    {
        Assert.Equal("network", DeviceRules.Of("bcmwlwifi.inf", null, "x").Warn);
        Assert.Equal("bluetooth", DeviceRules.Of("rtkbtusb.inf", null, "x").Warn);
        Assert.Null(DeviceRules.Of("rknpu.inf", null, "x").Warn);
    }

    [Theory]
    [InlineData(0u, true, 0u, DeviceState.Works)]
    [InlineData(0u, false, 0u, DeviceState.Starting)]
    [InlineData(0u, false, 10u, DeviceState.Error)]
    [InlineData(0u, false, 28u, DeviceState.NoDriver)]
    [InlineData(0u, false, 14u, DeviceState.NeedsRestart)]
    [InlineData(1u, false, 22u, DeviceState.Off)]
    [InlineData(1u, true, 0u, DeviceState.TurnsOff)]
    [InlineData(0u, false, 22u, DeviceState.TurnsOn)]
    [InlineData(0x20u, true, 0u, DeviceState.Reinstalls)]
    [InlineData(0x21u, false, 22u, DeviceState.Off)]
    public void StatesSayWhatIsAndWhatComes(uint flags, bool started, uint problem, DeviceState state) =>
        Assert.Equal(state, DriverDevice.StateOf(flags, new DeviceNode(started, problem)));

    [Fact]
    public async Task OffAndOnWaitForTheRestart()
    {
        Assert.Null(await _rig.Changer.ChangeAsync(DeviceChanger.Off, [DeviceRig.Gpu]));
        Assert.Equal(1u, _rig.Flags(DeviceRig.Gpu));
        Assert.Equal(DeviceState.TurnsOff, _rig.One(DeviceRig.Gpu).State);
        Assert.Equal("user", _rig.Guard.Read().Off?.By);
        Assert.Equal(new[] { "/create", "/run", "/delete" }, _rig.Rig.Runner.Calls.Select(c => c.Split(' ')[1]));
        Assert.Contains("/ru SYSTEM", _rig.Rig.Runner.Calls[0]);
        Assert.Contains(@"/tr ""\""C:\x\rktool-helper.exe\"" devices apply""", _rig.Rig.Runner.Calls[0]);
        // Never something that changes the device now.
        Assert.DoesNotContain(_rig.Rig.Runner.Calls, c => c.Contains("pnputil") || c.Contains("/disable-device"));
        Assert.Null(await _rig.Changer.ChangeAsync(DeviceChanger.On, [DeviceRig.Gpu]));
        Assert.Equal(0u, _rig.Flags(DeviceRig.Gpu));
        Assert.Null(_rig.Guard.Read().Off);
        Assert.Empty(Directory.GetFiles(_rig.Rig.Layout.State, "devices.json"));
    }

    [Theory]
    [InlineData(DeviceChanger.Off, DeviceRig.Disk, "not_allowed")]
    [InlineData(DeviceChanger.Off, DeviceRig.Bus, "not_allowed")]
    [InlineData(DeviceChanger.Reinstall, DeviceRig.Disk, "not_allowed")]
    [InlineData(DeviceChanger.Off, @"PCI\VEN_1234\1", "bad_device")]
    [InlineData(DeviceChanger.Off, @"ACPI\RKCP9999\0", "bad_device")]
    [InlineData(DeviceChanger.Off, @"..\Services\x", "bad_device")]
    [InlineData("delete", DeviceRig.Gpu, "not_allowed")]
    public async Task TheElevatedSideRefuses(string change, string id, string code)
    {
        // One bad one stops all of them.
        Assert.Equal(code, await _rig.Changer.ChangeAsync(change, [DeviceRig.Gpu, id]));
        Assert.Equal(0u, _rig.Flags(DeviceRig.Gpu));
        Assert.Empty(_rig.Rig.Runner.Calls);
        // Also in the task, whatever the note says.
        Assert.False(_rig.Changer.Apply(change, [DeviceRig.Gpu, id]));
        Assert.Equal(0u, _rig.Flags(DeviceRig.Gpu));
    }

    [Fact]
    public async Task ATaskThatDoesNotRunIsAFailure()
    {
        _rig.TaskRuns = false;
        Assert.Equal("change_failed", await _rig.Changer.ChangeAsync(DeviceChanger.Off, [DeviceRig.Gpu]));
        Assert.Null(_rig.Guard.Read().Off);
    }

    [Fact]
    public async Task TheWindowGetsTheAnswerOfTheHelper()
    {
        var s = _rig.Service();
        await s.ChangeAsync(DeviceRig.Net, false, default);
        Assert.Equal(1u, _rig.Flags(DeviceRig.Net));
        var e = await Assert.ThrowsAsync<UpdateException>(() => s.ChangeAsync(DeviceRig.Disk, false, default));
        Assert.Equal("not_allowed", e.Code);
        _rig.Rig.Helper.Refuse = true;
        e = await Assert.ThrowsAsync<UpdateException>(() => s.ChangeAsync(DeviceRig.Net, true, default));
        Assert.Equal("rights_refused", e.Code);
    }

    // ---- reinstall ----------------------------------------------------------

    private static byte[] Zip(string version) => Rig.DriverZip(version, ("maliwddm", Rig.Inf("gpu", "12/20/2026", "3.0.0.2")));

    private void Unpack(byte[] zip, string folder)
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

    private string Kept => Path.Combine(_rig.Rig.Layout.Packages, "drivers");
    private string Left => Path.Combine(_rig.Rig.Root, "ProgramData", "drivers");
    private void Offline() { _rig.Rig.Net.DeadHosts.Add("api.github.com"); _rig.Rig.Net.DeadHosts.Add("github.com"); }
    private string[] Installs => _rig.Rig.Runner.Calls.Where(c => c.Contains("/online")).ToArray();

    [Fact]
    public async Task ReinstallTakesThePackageOnTheDiskWithoutANetwork()
    {
        Unpack(Zip("0.9.2"), Kept);
        Offline();
        await _rig.Service().ReinstallAsync([DeviceRig.Gpu], null, default);
        Assert.Contains("install.cmd\" /online tspi3m\"", Assert.Single(Installs));
        Assert.Equal(ConfigFlags.Reinstall, _rig.Flags(DeviceRig.Gpu));
        Assert.Equal(0u, _rig.Flags(DeviceRig.Net));
        Assert.Empty(_rig.Rig.Net.Requests);
        Assert.True(LocalPackage.IsWhole(Kept));
    }

    [Fact]
    public async Task WhatTheSetupOfWindowsLeftIsCopiedFirst()
    {
        Unpack(Zip("0.9.3"), Left);
        Unpack(Zip("0.9.2"), Kept);
        Offline();
        await _rig.Service().ReinstallAsync([DeviceRig.Gpu], null, default);
        Assert.Contains(Path.Combine("work", "local"), Assert.Single(Installs));
        Assert.Equal("0.9.3", LocalPackage.VersionOf(Kept, "tspi3m")?.ToString());
    }

    [Fact]
    public async Task APackageOfAUserIsNotRun()
    {
        Unpack(Zip("0.9.3"), Left);
        _rig.Rig.Admins = f => !f.EndsWith("install.cmd");
        Offline();
        var e = await Assert.ThrowsAsync<UpdateException>(() => _rig.Service().ReinstallAsync([DeviceRig.Gpu], null, default));
        Assert.Equal("package_damaged", e.Code);
        Assert.Empty(Installs);
        Assert.Equal(0u, _rig.Flags(DeviceRig.Gpu));
    }

    [Fact]
    public async Task WithoutAPackageTheReleasedOneIsDownloaded()
    {
        _rig.Rig.Release(Products.DriverRepo, "0.9.2", false, ("rockchip-drivers-arm64-0.9.2.zip", Zip("0.9.2")));
        await _rig.Service().ReinstallAsync([DeviceRig.Gpu, DeviceRig.Net], null, default);
        Assert.Single(Installs);
        Assert.Equal((ConfigFlags.Reinstall, ConfigFlags.Reinstall), (_rig.Flags(DeviceRig.Gpu), _rig.Flags(DeviceRig.Net)));
        Assert.True(LocalPackage.IsWhole(Kept));
    }

    [Fact]
    public async Task ADamagedPackageIsDownloadedAgain()
    {
        Unpack(Zip("0.9.2"), Kept);
        File.WriteAllText(Path.Combine(Kept, "drivers", "maliwddm", "maliwddm.inf"), "damaged");
        _rig.Rig.Release(Products.DriverRepo, "0.9.2", false, ("rockchip-drivers-arm64-0.9.2.zip", Zip("0.9.2")));
        await _rig.Service().ReinstallAsync([DeviceRig.Gpu], null, default);
        Assert.Single(Installs);
        Assert.True(LocalPackage.IsWhole(Kept));
        Assert.Equal(ConfigFlags.Reinstall, _rig.Flags(DeviceRig.Gpu));
    }

    [Fact]
    public async Task NoPackageAndNoNetworkChangesNothing()
    {
        Offline();
        var e = await Assert.ThrowsAsync<UpdateException>(() => _rig.Service().ReinstallAsync([DeviceRig.Gpu], null, default));
        Assert.Equal("no_package", e.Code);
        Assert.Equal(0u, _rig.Flags(DeviceRig.Gpu));
        Assert.Empty(_rig.Rig.Runner.Calls);
    }

    [Fact]
    public async Task AFailedInstallMarksNothing()
    {
        Unpack(Zip("0.9.2"), Kept);
        _rig.Rig.Runner.OnRun = (_, args, _) => args.Contains("/online") ? 1 : 0;
        var e = await Assert.ThrowsAsync<UpdateException>(() => _rig.Service().ReinstallAsync([DeviceRig.Gpu], null, default));
        Assert.Equal("install_failed", e.Code);
        Assert.Equal(0u, _rig.Flags(DeviceRig.Gpu));
        Assert.True(LocalPackage.IsWhole(Kept));
    }

    [Fact]
    public async Task ReinstallAllLeavesOffWhatTheUserTurnedOff()
    {
        await _rig.Changer.ChangeAsync(DeviceChanger.Off, [DeviceRig.Gpu, DeviceRig.Net]);
        var all = DriverService.AllOf(_rig.Service().Get());
        Assert.DoesNotContain(DeviceRig.Gpu, all);
        Assert.DoesNotContain(DeviceRig.Net, all);
        Assert.DoesNotContain(DeviceRig.Disk, all);
        Assert.Contains(DeviceRig.Bus, all);
        Assert.Contains(DeviceRig.Bare, all);
        // What the guard turned off is what has to be repaired.
        _rig.Guard.Write(GuardLogic.Act(new GuardState(), "1.0.0.20", "dwm", _rig.Rig.Now));
        Assert.Contains(DeviceRig.Gpu, DriverService.AllOf(_rig.Service().Get()));
        Unpack(Zip("0.9.2"), Kept);
        await _rig.Service().ReinstallAsync([DeviceRig.Gpu], null, default);
        Assert.Equal(ConfigFlags.Reinstall, _rig.Flags(DeviceRig.Gpu));
        Assert.Equal((null, null), (_rig.Guard.Read().Off, _rig.Guard.Read().Acted));
    }

    // ---- the page -------------------------------------------------------------

    private sealed class Keys : IUpdateTexts
    {
        public string Get(string key) => key switch
        {
            "State_Error" => "error {0}", "Closed" => "closed {0}", "WhyVersion" => "v{0}", "StepFormat" => "{0}: {1}", "Error_unheard" => "", "ErrorOther" => "other {0}", _ => key,
        };
    }

    private static readonly RemoteControl Open = RemoteControl.Empty with { Opened = RemoteControl.ClosedByDefault };

    [Fact]
    public async Task ThePageIsHiddenAndReadsNothingUntilItIsOpened()
    {
        var b = new FakeBackend();
        var vm = new DriversViewModel(b, new Keys(), new Keys(), "en");
        await vm.LoadAsync();
        Assert.True(vm.IsHidden);
        Assert.False(vm.IsGraphicsOff);
        await vm.TurnAsync(DeviceRig.Gpu, true);
        await vm.ReinstallAsync([DeviceRig.Gpu]);
        Assert.Empty(b.Calls);
        b.Control = Open;
        vm.ControlChanged();
        await vm.LoadAsync();
        Assert.False(vm.IsHidden);
        Assert.Equal(5, vm.Rows.Count);
    }

    [Fact]
    public async Task ThePageSaysWhatIsOffAndWhy()
    {
        var b = new FakeBackend { Control = Open };
        var vm = new DriversViewModel(b, new Keys(), new Keys(), "en");
        await vm.LoadAsync();
        Assert.True(vm.IsGraphicsOff);
        Assert.StartsWith("Why_dwm WhyPicture (v3.13.27.110, 2026-12-", vm.GraphicsText);
        Assert.Equal(("State_Off", "TurnOn", true), (vm.Rows[0].State, vm.Rows[0].SwitchText, vm.Rows[0].CanSwitch));
        var disk = vm.Rows.Single(r => r.Driver.StartsWith("dwcsdhc"));
        Assert.Equal((false, false), (disk.CanReinstall, disk.CanSwitch));
        Assert.Equal("error 10", vm.Rows.Single(r => r.Driver.StartsWith("rknpu")).State);
        Assert.True(vm.RestartNeeded);
        await vm.TurnAsync(DeviceRig.Gpu, true);
        Assert.False(vm.IsGraphicsOff);
        Assert.Equal("State_TurnsOn", vm.Rows[0].State);
        b.DeviceError = "unheard";
        await vm.TurnAsync(DeviceRig.Gpu, false);
        Assert.Equal("other unheard", vm.Result);
        Assert.False(vm.IsWorking);
    }

    [Fact]
    public async Task AClosedPageSaysWhy()
    {
        var b = new FakeBackend { Control = Open with { Closed = new Dictionary<string, ControlText> { [RemoteControl.DriverOff] = new("Bad.", "坏") } } };
        var vm = new DriversViewModel(b, new Keys(), new Keys(), "en");
        await vm.LoadAsync();
        Assert.Equal("closed Bad.", vm.ClosedText);
        Assert.True(vm.Rows[0].CanSwitch);
        Assert.False(vm.Rows[0].SwitchOpen);
        Assert.True(vm.Rows[0].ReinstallOpen);
    }

    [Fact]
    public void WhatTheFirmwareHidesIsListedAndSaid()
    {
        _rig.Add(@"ACPI\RKCP3576\0", "rknpu.inf", "ACPI\\RKCP3576");
        _rig.Nodes.All.Remove(DeviceRig.Gpu);
        _rig.Nodes.All.Remove(DeviceRig.Net);
        var o = _rig.Service().Get();
        Assert.Equal("firmware", o.GraphicsOff?.By);
        Assert.Equal(DeviceState.FirmwareOff, o.Devices[0].State);
        // Nothing else that is not there: the menu has no switch for it.
        Assert.DoesNotContain(o.Devices, d => d.Id == DeviceRig.Net);
        Assert.DoesNotContain(DeviceRig.Gpu, DriverService.AllOf(o));
        // Off in Windows as well: the firmware comes first.
        _rig.Rig.Registry.SetDword($@"{RegistryPaths.Enum}\{DeviceRig.Gpu}", "ConfigFlags", 1);
        Assert.Equal("firmware", _rig.Service().Get().GraphicsOff?.By);
        // The same chip under another number is no device that was turned off.
        _rig.Add(@"ACPI\RKCP7402\1", "maliwddm.inf", "ACPI\\RKCP7402");
        o = _rig.Service().Get();
        Assert.Null(o.GraphicsOff);
        Assert.Single(o.Devices, d => d.IsGraphics);
    }

    [Fact]
    public async Task WhatTheFirmwareHidesHasNoButtons()
    {
        var b = new FakeBackend { Control = Open };
        var gpu = b.Devices.Devices[0] with { Node = null, IsHiddenByFirmware = true };
        b.Devices = new DeviceOverview([gpu], new GraphicsOff("firmware", null, gpu.Version, default));
        var vm = new DriversViewModel(b, new Keys(), new Keys(), "en");
        await vm.LoadAsync();
        Assert.True(vm.IsGraphicsOff);
        Assert.Equal("Why_firmware", vm.GraphicsText);
        Assert.Equal((false, false), (vm.HasGraphicsReinstall, vm.HasGraphicsSwitch));
        Assert.Equal(("State_FirmwareOff", false, false), (vm.Rows[0].State, vm.Rows[0].CanReinstall, vm.Rows[0].CanSwitch));
        Assert.False(vm.RestartNeeded);
    }

    [Fact]
    public void OnAnotherRk3588BoardOnlyOurDriversAreKnown()
    {
        const string gpu = @"ACPI\RKCP7410\0";
        _rig.Rig.Registry.SetString(RegistryPaths.Bios, "SystemProductName", "Some other board");
        _rig.Add(gpu, "maliwddm.inf", "ACPI\\RKCP7410");
        _rig.Add(@"ACPI\RKCP3588\0", "rknpumcdm.inf", "ACPI\\RKCP3588");
        Assert.Equal("rk3588", _rig.Rig.Machine.DriverBoard);
        _rig.Nodes.All.Remove(DeviceRig.Gpu);
        // Not the drivers of others: the disk, the bus, the network, a device without any.
        Assert.Equal([gpu, @"ACPI\RKCP3588\0"], _rig.Service().Get().Devices.Select(d => d.Id));
        Assert.DoesNotContain(_rig.List(), d => d.Id == DeviceRig.Net || d.Id == DeviceRig.Disk || d.Id == DeviceRig.Bus || d.Id == DeviceRig.Bare);
    }

    [Fact]
    public void ASimilarNameOnAnotherChipIsNoBoardOfOurs()
    {
        Assert.Equal("tspi3m", _rig.Rig.Machine.DriverBoard);
        _rig.Add(@"ACPI\RKCP7410\0", "maliwddm.inf", "ACPI\\RKCP7410");
        Assert.Null(_rig.Rig.Machine.Board);
        Assert.Equal("rk3588", _rig.Rig.Machine.DriverBoard);
    }

    [Fact]
    public void OnAnyOtherComputerNothingIsKnownOrDone()
    {
        _rig.Rig.Registry.SetString(RegistryPaths.Bios, "SystemProductName", "Some laptop");
        Assert.Null(_rig.Rig.Machine.DriverBoard);
        Assert.Empty(_rig.Service().Get().Devices);
    }

    // ---- the switch -----------------------------------------------------------

    private static RemoteControl Parse(string json, string app = "0.1.2") => RemoteControl.Parse(Encoding.UTF8.GetBytes(json), app)!;

    [Fact]
    public void ClosedUntilTheFileOrThisComputerOpensIt()
    {
        foreach (var c in new[] { RemoteControl.Empty, Parse("""{"schema":1,"withdrawn":[],"closed":[],"notice":null}""") })
        {
            Assert.All(RemoteControl.ClosedByDefault, f => Assert.False(c.IsOpen(f)));
            Assert.All(RemoteControl.ClosedByDefault, f => Assert.True(c.IsHidden(f)));
            Assert.True(c.IsOpen(RemoteControl.Ssh));
        }
        var open = Parse("""{"schema":1,"open":[{"function":"driver-off"},{"function":"ssh"},{"function":"graphics-guard","from":"0.1.3"},7]}""");
        Assert.Equal(new[] { "driver-off" }, open.Opened);
        Assert.True(open.IsOpen(RemoteControl.DriverOff));
        Assert.True(Parse("""{"schema":1,"open":[{"function":"graphics-guard","from":"0.1.2"}]}""").IsOpen(RemoteControl.GraphicsGuard));
        // Closed goes before open.
        var both = Parse("""{"schema":1,"open":[{"function":"driver-off"}],"closed":[{"function":"driver-off"}]}""");
        Assert.Equal((false, false), (both.IsOpen(RemoteControl.DriverOff), both.IsHidden(RemoteControl.DriverOff)));

        var r = new FakeRegistry();
        r.SetDword(LocalFeatures.Key, "graphics-guard", 1);
        r.SetDword(LocalFeatures.Key, "driver-off", 0);
        r.SetDword(LocalFeatures.Key, "ssh", 0);
        var here = open.With(LocalFeatures.Read(r));
        Assert.Equal((true, false, true), (here.IsOpen(RemoteControl.GraphicsGuard), here.IsOpen(RemoteControl.DriverOff), here.IsOpen(RemoteControl.Ssh)));
    }

    // ---- crash dumps ------------------------------------------------------------

    private static byte[] Dump(ulong parameter = 0, ulong stack = 0, string? blamed = null)
    {
        var d = new byte[0x4000];
        "PAGEDU64"u8.CopyTo(d);
        void U32(int at, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(at), v);
        void U64(int at, ulong v) => BinaryPrimitives.WriteUInt64LittleEndian(d.AsSpan(at), v);
        void Text(int at, string s) { U32(at, (uint)s.Length); Encoding.Unicode.GetBytes(s).CopyTo(d, at + 4); }
        U32(0x38, 0xD1);
        U64(0x40, 7);
        U64(0x58, parameter);
        U32(0xF98, 4);
        foreach (var (i, v) in new (int, uint)[] { (10, 0x2100), (11, 0x20), (12, 0x2200), (13, 2), (16, blamed is null ? 0u : 0x3000u) }) U32(0x2000 + (i * 4), v);
        U64(0x2108, stack);
        Text(0x2400, @"\SystemRoot\system32\ntoskrnl.exe");
        Text(0x2500, @"\SystemRoot\System32\DriverStore\FileRepository\maliwddm.inf_arm64_1\maliwddm.sys");
        if (blamed is not null) Text(0x3000, blamed);
        U32(0x2200, 0x2400);
        U64(0x2238, 0xfffff80010000000);
        U32(0x2248, 0x1000000);
        U32(0x2290, 0x2500);
        U64(0x22C8, 0xfffff80020000000);
        U32(0x22D8, 0xa3000);
        return d;
    }

    [Fact]
    public void ADumpNamesADriverThatHasToDoWithIt()
    {
        Assert.Null(MiniDump.Read(new byte[0x4000]));
        Assert.Null(MiniDump.Read(Dump()[..0x1000]));
        var plain = MiniDump.Read(Dump(0xfffff80010000010, 0xfffff80010000020))!;
        Assert.Equal((0xD1u, 7ul), (plain.Code, plain.FirstParameter));
        // It is loaded, and that is all.
        Assert.False(plain.Names("maliwddm.sys"));
        Assert.True(MiniDump.Read(Dump(parameter: 0xfffff80020000010))!.Names("maliwddm.sys"));
        Assert.True(MiniDump.Read(Dump(stack: 0xfffff800200a2fff))!.Names("maliwddm.sys"));
        Assert.False(MiniDump.Read(Dump(stack: 0xfffff800200a3000))!.Names("maliwddm.sys"));
        Assert.True(MiniDump.Read(Dump(blamed: "maliwddm.sys"))!.Names("maliwddm.sys"));
    }

    public void Dispose() => _rig.Dispose();
}
