// SPDX-License-Identifier: GPL-2.0-only
using RockchipTools.Core.Devices;
using RockchipTools.Core.Update;
using RockchipTools.Core.ViewModels;

namespace RockchipTools.Core.Tests;

// A ROCK 5B with a firmware that has no GPU, and a made-up driver package.
public sealed class OtherRk3588Tests : IDisposable
{
    private const string Enum = RegistryPaths.Enum + @"\ACPI\";
    private const string BootKey = @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters";
    private static readonly byte[] Gpu = Rig.Inf("gpu", "12/20/2026", "3.0.0.2");
    private readonly Rig _rig = new("ROCK 5B", "edk2-rk3588 v1.1");
    private readonly FakeNodes _nodes = new();
    // What the made-up install.cmd ends with, and the line for programs.
    private int _exit;
    private string _line = "";

    public OtherRk3588Tests()
    {
        _rig.Registry.SetString(RegistryPaths.Bios, "SystemManufacturer", "Radxa");
        Cores("D05", "D05", "D05", "D05", "D0B", "D0B", "D0B", "D0B");
        _rig.Registry.SetString(Enum + @"RKCPFE2C\0", "DeviceDesc", "x");
        _rig.Registry.SetDword(BootKey, "BootId", 7);
        _rig.Registry.SetString(@"SYSTEM\CurrentControlSet\Control", "SystemStartOptions", " TESTSIGNING  NOEXECUTE=OPTIN");
        _rig.Runner.OnRun = (file, args, line) =>
        {
            if (!args.Contains("install.cmd")) return 0;
            if (args.Contains("/uninstall"))
            {
                File.Delete(_rig.SetupRecord);
                File.Delete(_rig.AcpiTable);
                return 0;
            }
            // As the real one: the record comes with the first change.
            if (_exit is 0 or 1)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_rig.SetupRecord)!);
                File.WriteAllText(_rig.SetupRecord, "{}");
            }
            if (_exit == 0 && args.Contains("/gputable")) File.WriteAllText(_rig.AcpiTable, "SSDT");
            line("maliwddm: staged maliwddm.inf 3.0.0.2");
            if (_line.Length > 0) line("##result " + _line);
            return _exit;
        };
    }

    private void Cores(params string[] models)
    {
        const string cpus = @"HARDWARE\DESCRIPTION\System\CentralProcessor";
        _rig.Registry.RemoveKeys(cpus);
        for (var i = 0; i < models.Length; i++) _rig.Registry.SetString($@"{cpus}\{i}", "Identifier", $"ARMv8 (64-bit) Family 8 Model {models[i]} Revision 200");
    }

    private void Publish(string version, int knows = 1) => _rig.Release(Products.DriverRepo, version, false,
        ($"rockchip-drivers-arm64-{version}.zip", Rig.DriverZipFor("rk3588", version, knows, ("maliwddm", Gpu))));

    private void Device(string hardware, string number, string? service, uint problem = 0)
    {
        _rig.Registry.SetString($@"{Enum}{hardware}\{number}", "Service", service ?? "");
        _nodes.All[$@"ACPI\{hardware}\{number}"] = new DeviceNode(problem == 0, problem);
    }

    private OtherBoard Board() => new(_rig.Machine, _rig.Layout, _nodes, _rig.Helper, _rig.Service())
    {
        SetupPackage = Path.Combine(_rig.Root, "ProgramData", "drivers"),
    };

    private string[] Scripts => _rig.Runner.Calls.Where(c => c.Contains("install.cmd")).ToArray();
    private void Restart() => _rig.Registry.SetDword(BootKey, "BootId", 8);

    [Fact]
    public async Task ItIsRecognisedByItsCores()
    {
        Assert.True(_rig.Machine.IsOtherRk3588);
        Assert.Equal((Boards.OtherRk3588, null, "RK3588", false, false),
            (_rig.Machine.KnownAs, _rig.Machine.DriverBoard, _rig.Machine.Soc, _rig.Machine.HasNpu, _rig.Machine.HasWifiFix));
        Assert.Equal(new OtherBoardStatus("Radxa ROCK 5B", PartState.Missing, PartState.Missing, false, null, false), Board().Get());
        // The Updates page offers nothing before it is set up.
        Publish("1.0.0");
        var s = _rig.Service();
        Assert.Equal("unknown_board", (await s.GetAsync(CheckMode.Now, default)).Items.Single(i => i.Id == "drivers").Note);
        Assert.Equal("unknown_board", Assert.Single((await s.InstallAsync(new Dictionary<string, string> { ["drivers"] = "1.0.0" }, null, default)).Items).Error);
        Assert.Empty(Scripts);
    }

    [Theory]
    [InlineData("JLCLab (LCKFB) TaishanPi 4M", "D05 D05 D05 D05 D0B D0B D0B D0B")]
    [InlineData("JLCLab (LCKFB) TaishanPi 3M", "D03 D03 D03 D03 D08 D08 D08 D08")]
    [InlineData("ArmSoM CM5-IO", "D03 D03 D03 D03 D08 D08 D08 D08")]
    [InlineData("Radxa ROCK 4D", "D03 D03 D03 D03 D08 D08 D08 D08")]
    [InlineData("LCKFB TaishanPi 1M", "D05 D05 D05 D05")]
    [InlineData("Some board with two cores less", "D05 D05 D05 D05 D0B D0B")]
    [InlineData("Some RK3566 board", "D05 D05 D05 D05")]
    [InlineData("Some laptop", "D4B D4B D4B D4B D44 D44 D44 D44")]
    [InlineData("", "")]
    public async Task EveryOtherComputerSeesNothingOfIt(string product, string cores)
    {
        _rig.Registry.SetString(RegistryPaths.Bios, "SystemProductName", product);
        Cores(cores.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        Publish("1.0.0");
        Assert.False(_rig.Machine.IsOtherRk3588);
        Assert.Null(Board().Get());
        foreach (var work in new Func<Task>[]
        {
            () => Board().SetUpAsync(true, null, default), () => Board().SetUpAsync(false, null, default), () => Board().RemoveAsync(null, default),
            // The elevated helper, whoever asks it.
            () => _rig.Installer.RepairDriversAsync((_, _, _) => Task.CompletedTask, default, DriverWay.Table),
            () => _rig.Installer.RepairDriversAsync((_, _, _) => Task.CompletedTask, default, DriverWay.Remove),
        }) Assert.Equal("unknown_board", (await Assert.ThrowsAsync<UpdateException>(work)).Code);
        Assert.Empty(_rig.Runner.Calls);
    }

    // The same cores in a computer whose firmware names neither the chip nor its devices.
    [Fact]
    public void TheCoresAloneAreNotEnough()
    {
        _rig.Registry.RemoveKeys(Enum + "RKCPFE2C");
        Assert.False(_rig.Machine.IsOtherRk3588);
        _rig.Registry.SetString(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", "Rockchip RK3588");
        Assert.True(_rig.Machine.IsOtherRk3588);
    }

    [Fact]
    public async Task WithTheTableThenARestartThenOutAgain()
    {
        Publish("1.0.0");
        var steps = new List<string>();
        var r = await Board().SetUpAsync(true, new Steps(p => steps.Add(p.Step)), default);
        Assert.Null(r.Error);
        Assert.EndsWith("install.cmd\" /online rk3588 /gputable /window\"", Assert.Single(Scripts));
        Assert.Contains("download", steps);
        Assert.Contains("install", steps);
        Assert.Equal(("table", true), (Board().Get()!.Last, Board().Get()!.Waits));

        Restart();
        Device("RKCP7410", "9", "maliwddm");
        Device("RKCP0381", "9", "vdpu383");
        Assert.Equal(new OtherBoardStatus("Radxa ROCK 5B", PartState.Works, PartState.Works, true, "table", false), Board().Get());
        Assert.Equal((Boards.OtherRk3588, false), (_rig.Machine.DriverBoard, _rig.Machine.HasNpu));

        // The package of the setup is on the disk: no network, no download.
        _rig.Net.Files.Clear();
        r = await Board().RemoveAsync(null, default);
        Assert.Null(r.Error);
        Assert.EndsWith("install.cmd\" /uninstall rk3588 /window\"", Scripts[^1]);
        Assert.Equal(("removed", true), (Board().Get()!.Last, Board().Get()!.Waits));
        Restart2();
        // Windows still knows the devices; they are not there any more.
        Assert.Equal(new OtherBoardStatus("Radxa ROCK 5B", PartState.Missing, PartState.Missing, false, "removed", false), Board().Get());
        Assert.Null(_rig.Machine.DriverBoard);

        void Restart2()
        {
            _rig.Registry.SetDword(BootKey, "BootId", 9);
            _nodes.All.Clear();
        }
    }

    // 0.9.4 has the table and the answer to its question, and nothing for programs.
    [Fact]
    public async Task ThePackageBeforeTheSwitchForPrograms()
    {
        Publish("0.9.4", 0);
        Assert.Null((await Board().SetUpAsync(true, null, default)).Error);
        Assert.EndsWith("install.cmd\" /online rk3588 /gputable /yes\"", Assert.Single(Scripts));
        // It refuses: its own words come along, and nothing depends on them.
        _rig.Runner.OnRun = (_, _, line) => { line("Windows build 26200"); line("  - There is an acpitabl.dat that is not from this package."); return 3; };
        var r = await Board().SetUpAsync(true, null, default);
        Assert.Equal(("package_refused", "There is an acpitabl.dat that is not from this package."), (r.Error, r.Reason));
    }

    [Fact]
    public async Task WhatIsInTheWayIsSwitchedInTheWindow()
    {
        File.WriteAllText(Path.Combine(_rig.Root, "hiberfil.sys"), "");
        Assert.True(Board().Get()!.Hibernation);
        await Board().PrepareAsync("hibernation", default);
        Assert.EndsWith("powercfg.exe /h off", _rig.Runner.Calls[^1]);
        _rig.Registry.SetString(@"SYSTEM\CurrentControlSet\Control", "SystemStartOptions", " NOEXECUTE=OPTIN");
        Assert.True(Board().Get()!.TestSigningOff);
        await Board().PrepareAsync("signing", default);
        Assert.EndsWith("bcdedit.exe /set testsigning on", _rig.Runner.Calls[^1]);
        Assert.Equal(("signing", true), (Board().Get()!.Last, Board().Get()!.Waits));
        // Not over Secure Boot, not something else, and not when Windows says no.
        _rig.Registry.SetDword(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled", 1);
        Assert.True(Board().Get()!.SecureBoot);
        var calls = _rig.Runner.Calls.Count;
        Assert.Equal("pkg_secure_boot", (await Assert.ThrowsAsync<UpdateException>(() => Board().PrepareAsync("signing", default))).Code);
        Assert.Equal("not_allowed", (await Assert.ThrowsAsync<UpdateException>(() => Board().PrepareAsync("format c:", default))).Code);
        Assert.Equal(calls, _rig.Runner.Calls.Count);
        _rig.Runner.OnRun = (_, _, _) => 1;
        Assert.Equal("pkg_hibernation", (await Assert.ThrowsAsync<UpdateException>(() => Board().PrepareAsync("hibernation", default))).Code);
        // One of our boards is never switched, whoever asks the helper.
        _rig.Registry.SetString(RegistryPaths.Bios, "SystemProductName", "JLCLab (LCKFB) TaishanPi 4M");
        calls = _rig.Runner.Calls.Count;
        Assert.Equal("unknown_board", await _rig.Installer.PrepareAsync("signing"));
        Assert.Equal(calls, _rig.Runner.Calls.Count);
    }

    // 0.1.1 said "up to date" here, and nothing could be installed.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheFirstInstallationIsOfferedOnTheUpdatesPage(bool open)
    {
        _rig.Registry.SetString(Enum + @"RKCP7410\0", "DeviceDesc", "x");
        _rig.Release(Products.DriverRepo, "0.9.4", false, ("rockchip-drivers-arm64-0.9.4.zip",
            Rig.DriverZipFor("rk3588", "0.9.4", 0, ("maliwddm", Gpu), ("rkohci", Rig.Inf("ohci", "12/20/2026", "1.0.0.1")))));
        var s = new UpdateService(_rig.Machine, new UpdateHttp(_rig.Net), _rig.Store, _rig.Helper, _rig.UserInstaller, _rig.Keys, () => _rig.Now) { Control = () => open ? Open : RemoteControl.Empty };
        UpdateItem One(UpdateOverview o, string id) => o.Items.Single(i => i.Id == id);
        var o = await s.GetAsync(CheckMode.Now, default);
        Assert.Equal((UpdateStatus.NotInstalled, 2, null), (One(o, "drivers").Status, One(o, "drivers").Changes, One(o, "drivers").Note));
        Assert.Equal(UpdateStatus.NotInstalled, One(o, "graphics").Status);
        Assert.Equal(2, Assert.Single((await s.PreviewAsync(["drivers"], default)).Items).Drivers.Count);
        // With test signing off the overview comes first, where that is switched.
        _rig.Registry.SetString(@"SYSTEM\CurrentControlSet\Control", "SystemStartOptions", "");
        var d = One(await s.GetAsync(CheckMode.Cached, default), "drivers");
        Assert.Equal(open ? (UpdateStatus.Unknown, "setup_first") : (UpdateStatus.NotInstalled, null), (d.Status, d.Note));
        _rig.Registry.SetString(@"SYSTEM\CurrentControlSet\Control", "SystemStartOptions", "TESTSIGNING");
        Assert.Null(Assert.Single((await s.InstallAsync(new Dictionary<string, string> { ["drivers"] = "0.9.4" }, null, default)).Items).Error);
        Assert.EndsWith("/online rk3588\"", Assert.Single(Scripts));
        // Somebody else drives the GPU: what is missing is no change, as before.
        _rig.Registry.SetString(Enum + @"RKCP7410\0", "Service", "othergpu");
        d = One(await s.GetAsync(CheckMode.Cached, default), "drivers");
        Assert.Equal((UpdateStatus.NotInstalled, 0), (d.Status, d.Changes));
        Assert.Equal(UpdateStatus.NotInstalled, One(await s.GetAsync(CheckMode.Cached, default), "graphics").Status);
        // Ours is in, and one of the package is missing because of somebody else's.
        _rig.Registry.SetString(Enum + @"RKCP7410\0", "Service", "maliwddm");
        _rig.Driver("oem5.inf", "maliwddm.inf", Gpu);
        Assert.Equal((UpdateStatus.UpToDate, 0), (One(await s.GetAsync(CheckMode.Cached, default), "drivers").Status, One(await s.GetAsync(CheckMode.Cached, default), "drivers").Changes));
    }

    [Fact]
    public async Task AFirmwareWithAGpuGetsTheDriversOnly()
    {
        Device("RKCP7410", "0", null, 28);
        Publish("1.0.0");
        Assert.Equal(PartState.NoDriver, Board().Get()!.Gpu);
        Assert.Null((await Board().SetUpAsync(false, null, default)).Error);
        Assert.EndsWith("install.cmd\" /online rk3588 /window\"", Assert.Single(Scripts));
        Assert.False(File.Exists(_rig.AcpiTable));
    }

    // An update asks for what is there; the package knows what that is.
    [Theory]
    [InlineData(1, "/online rk3588 /keep /window\"")]
    [InlineData(0, "/online rk3588\"")]
    public async Task AnUpdateKeepsTheChoiceAndNeverAddsTheTable(int knows, string wanted)
    {
        Device("RKCP7410", "9", "maliwddm");
        File.WriteAllText(_rig.AcpiTable, "SSDT");
        Publish("1.0.0", knows);
        var r = await _rig.Service().InstallAsync(new Dictionary<string, string> { ["drivers"] = "1.0.0" }, null, default);
        Assert.Null(Assert.Single(r.Items).Error);
        Assert.EndsWith(wanted, Assert.Single(Scripts));
        Assert.Null(Board().Get()!.Last);
    }

    [Fact]
    public async Task ABoardWithANameGetsNoSwitches()
    {
        using var rig = new Rig();
        rig.Release(Products.DriverRepo, "1.0.0", false, ("rockchip-drivers-arm64-1.0.0.zip", Rig.DriverZipFor("tspi3m", "1.0.0", 1, ("maliwddm", Gpu))));
        await rig.Service().InstallAsync(new Dictionary<string, string> { ["drivers"] = "1.0.0" }, null, default);
        Assert.EndsWith("install.cmd\" /online tspi3m\"", Assert.Single(rig.Runner.Calls, c => c.Contains("install.cmd")));
    }

    [Fact]
    public async Task APackageFromBeforeIsNotDownloaded()
    {
        Publish("0.9.3", -1);
        Assert.Equal("package_old", (await Board().SetUpAsync(true, null, default)).Error);
        Assert.DoesNotContain(_rig.Net.Requests, q => q.Url.EndsWith(".zip", StringComparison.Ordinal) && q.From is null);
        Assert.Null(_rig.Helper.Server);
        // A newer one on the disk goes first.
        Unpack(Rig.DriverZipFor("rk3588", "0.9.4", 0, ("maliwddm", Gpu)), Path.Combine(_rig.Root, "ProgramData", "drivers"));
        Assert.Null((await Board().SetUpAsync(true, null, default)).Error);
        Assert.Single(Scripts);
    }

    [Theory]
    [InlineData(3, """{"format":1,"state":"refused","codes":["other_table"],"table":[]}""", "pkg_other_table")]
    [InlineData(3, """{"format":1,"state":"refused","codes":["new_word","secure_boot","test_signing"]}""", "pkg_secure_boot")]
    [InlineData(3, """{"format":1,"state":"refused","codes":["new_word"]}""", "package_refused")]
    [InlineData(3, "", "package_refused")]
    [InlineData(3, "broken", "package_refused")]
    [InlineData(1, """{"format":1,"state":"refused","codes":["clock"]}""", "pkg_clock")]
    [InlineData(4, """{"format":1,"state":"restart","codes":["test_signing"]}""", "pkg_restart")]
    public async Task ARefusalSaysWhyAndNothingIsTakenBack(int exit, string line, string code)
    {
        (_exit, _line) = (exit, line);
        Publish("1.0.0");
        var r = await Board().SetUpAsync(true, null, default);
        Assert.Equal((code, false), (r.Error, r.Undone));
        Assert.Single(_rig.Runner.Calls);
        Assert.Equal(code == "pkg_restart" ? "signing" : null, Board().Get()!.Last);
        Assert.False(File.Exists(_rig.AcpiTable));
    }

    [Fact]
    public async Task AnInstallThatFailsHalfwayIsTakenBack()
    {
        (_exit, _line) = (1, """{"format":1,"state":"failed","codes":["gpu_firmware"]}""");
        Publish("1.0.0");
        var r = await Board().SetUpAsync(true, null, default);
        Assert.Equal(("pkg_gpu_firmware", true), (r.Error, r.Undone));
        Assert.Equal(2, Scripts.Length);
        Assert.Contains("/uninstall rk3588 /window", Scripts[1]);
        Assert.Null(Board().Get()!.Last);
        // With an earlier installation in place that one must stay.
        _rig.Runner.Calls.Clear();
        Directory.CreateDirectory(Path.GetDirectoryName(_rig.SetupRecord)!);
        File.WriteAllText(_rig.SetupRecord, "{}");
        await Board().SetUpAsync(true, null, default);
        Assert.DoesNotContain(_rig.Runner.Calls, c => c.Contains("/uninstall"));
        Assert.True(File.Exists(_rig.SetupRecord));
    }

    [Fact]
    public async Task RemovingWithoutARecordAndHalfway()
    {
        Publish("1.0.0");
        foreach (var (exit, code) in new[] { (2, "pkg_no_record"), (1, "remove_failed") })
        {
            _rig.Runner.OnRun = (_, _, _) => exit;
            Assert.Equal(code, (await Board().RemoveAsync(null, default)).Error);
        }
        Assert.Null(Board().Get()!.Last);
    }

    [Fact]
    public void DriversOfOthersAndOnesThatDoNotStart()
    {
        Device("RKCP7410", "0", "othergpu");
        Device("RKCP0381", "0", "vdpu383");
        Device("RKCP0981", "0", "vdpu383", 10);
        Assert.Equal((PartState.Foreign, PartState.Failed), (Board().Get()!.Gpu, Board().Get()!.Video));
        Device("RKCP7410", "0", "maliwddm", 43);
        Assert.Equal(PartState.Failed, Board().Get()!.Gpu);
    }

    // One of our boards can play one of others, but in no release.
    [Theory]
    [InlineData("0.1.2-ci.7", true)]
    [InlineData("0.1.2", false)]
    public void TheTestSwitchCountsInDevelopmentBuildsOnly(string version, bool plays)
    {
        using var rig = new Rig("JLCLab (LCKFB) TaishanPi 4M", "v1.1", version);
        for (var i = 0; i < 8; i++) rig.Registry.SetString($@"HARDWARE\DESCRIPTION\System\CentralProcessor\{i}", "Identifier", $"ARMv8 (64-bit) Family 8 Model {(i < 4 ? "D05" : "D0B")} Revision 200");
        rig.Registry.SetString(Enum + @"RKCPFE2C\0", "DeviceDesc", "x");
        Assert.Equal("tspi4m", rig.Machine.KnownAs);
        rig.Registry.SetDword(Machine.TestKey, "OtherBoard", 1);
        Assert.Equal(plays ? "rk3588" : "tspi4m", rig.Machine.KnownAs);
        Assert.Equal(plays, rig.HelperMachine.IsOtherRk3588);
    }

    // ---- the card ----------------------------------------------------------

    private sealed class Texts : IUpdateTexts
    {
        public string Get(string key) => key is "ErrorOther" or "Head" or "LineGpu" or "Closed" ? key + " {0}" : key;
    }

    private static readonly RemoteControl Open = RemoteControl.Parse("""{"schema":1,"open":[{"function":"other-rk3588"}]}"""u8.ToArray(), "0.1.2")!;

    private static async Task<(OtherBoardViewModel Card, FakeBackend Backend)> CardAsync(OtherBoardStatus? status, RemoteControl? control = null)
    {
        var backend = new FakeBackend { OtherBoard = status, Control = control ?? Open };
        var card = new OtherBoardViewModel(backend, new Texts(), new Texts(), "en");
        await card.LoadAsync();
        return (card, backend);
    }

    private static OtherBoardStatus Is(PartState gpu, string? last = null, bool waits = false, bool table = false) => new("Radxa ROCK 5B", gpu, gpu, table, last, waits);

    [Theory]
    [InlineData(PartState.Missing, null, false, OtherBoardView.OfferTable, true, false)]
    [InlineData(PartState.Missing, "removed", false, OtherBoardView.OfferTable, true, false)]
    [InlineData(PartState.Missing, "signing", true, OtherBoardView.WaitsSigning, false, false)]
    [InlineData(PartState.Missing, "signing", false, OtherBoardView.OfferTable, true, false)]
    [InlineData(PartState.Missing, "table", true, OtherBoardView.WaitsSetUp, false, true)]
    [InlineData(PartState.Missing, "table", false, OtherBoardView.NotStarted, true, true)]
    [InlineData(PartState.NoDriver, null, false, OtherBoardView.OfferDrivers, true, false)]
    [InlineData(PartState.NoDriver, "plain", true, OtherBoardView.WaitsSetUp, false, true)]
    [InlineData(PartState.Works, "table", false, OtherBoardView.Works, false, true)]
    [InlineData(PartState.Works, "removed", true, OtherBoardView.WaitsRemoved, false, false)]
    [InlineData(PartState.Failed, "table", false, OtherBoardView.NotStarted, true, true)]
    [InlineData(PartState.Foreign, null, false, OtherBoardView.Foreign, false, false)]
    public async Task EveryStateHasItsCard(PartState gpu, string? last, bool waits, OtherBoardView view, bool setUp, bool remove)
    {
        var (card, _) = await CardAsync(Is(gpu, last, waits));
        Assert.Equal((view, setUp, remove), (card.View, card.CanSetUp, card.CanRemove));
        Assert.Equal(waits, card.NeedsRestart);
        Assert.Equal("Head Radxa ROCK 5B", card.Name);
        Assert.Equal("LineGpu Part_" + gpu, card.GpuLine);
        Assert.True(card.IsShown);
        // The way back is there to read before anything begins.
        if (view is OtherBoardView.OfferTable or OtherBoardView.OfferDrivers) Assert.True(card.HasWayBack);
    }

    [Fact]
    public async Task OneThingFirst()
    {
        var all = Is(PartState.Missing) with { SecureBoot = true, TestSigningOff = true, Hibernation = true };
        var (card, backend) = await CardAsync(all);
        Assert.Equal((OtherBoardView.NeedsSecureBootOff, false, false), (card.View, card.CanSetUp, card.CanPrepare));
        (card, backend) = await CardAsync(all with { SecureBoot = false });
        Assert.Equal((OtherBoardView.NeedsSigning, false, "Prepare_signing"), (card.View, card.CanSetUp, card.PrepareText));
        await card.PrepareAsync();
        Assert.Contains("other board prepare signing", backend.Calls);
        Assert.Equal((OtherBoardView.WaitsSigning, true, false), (card.View, card.NeedsRestart, card.HasResult));
        (card, backend) = await CardAsync(all with { SecureBoot = false, TestSigningOff = false });
        Assert.Equal(OtherBoardView.NeedsNoHibernation, card.View);
        backend.OtherBoardOutcome = new UpdateOutcome("drivers", "rights_refused", false);
        await card.PrepareAsync();
        Assert.Equal("Error_rights_refused", card.Result);
        backend.OtherBoardOutcome = null;
        await card.PrepareAsync();
        Assert.Equal((OtherBoardView.OfferTable, true, false), (card.View, card.CanSetUp, card.HasResult));
        // Hibernation is in the way of the table only; closed, nothing is switched.
        Assert.Equal(OtherBoardView.OfferDrivers, (await CardAsync(Is(PartState.NoDriver) with { Hibernation = true })).Card.View);
        Assert.False((await CardAsync(all, RemoteControl.Empty)).Card.CanPrepare);
    }

    [Fact]
    public async Task OtherComputersHaveNoCard()
    {
        var (card, _) = await CardAsync(null);
        Assert.Equal((false, false, false, ""), (card.IsShown, card.CanSetUp, card.CanRemove, card.Text));
    }

    [Fact]
    public async Task ClosedItShowsThePageAndDoesNothing()
    {
        Assert.True(RemoteControl.Empty.IsHidden(RemoteControl.AnyRk3588));
        var (card, backend) = await CardAsync(Is(PartState.Missing), RemoteControl.Empty);
        Assert.Equal((OtherBoardView.LinkOnly, true, false, false), (card.View, card.HasPageLink, card.CanSetUp, card.CanRemove));
        await card.SetUpAsync();
        Assert.DoesNotContain(backend.Calls, c => c.StartsWith("other board"));
        // Closed for this kind of board while it is open for others, with a reason.
        backend.Control = RemoteControl.Parse("""
            {"schema":1,"open":[{"function":"other-rk3588","from":"0.1.2"}],
             "boards":{"rk3588":{"closed":[{"function":"other-rk3588","reason":{"en":"Wait for 0.9.6.","zh-Hans":"请等 0.9.6。"}}]}}}
            """u8.ToArray(), "0.1.2")!.For("rk3588");
        card.ControlChanged();
        Assert.Equal((OtherBoardView.LinkOnly, "Closed Wait for 0.9.6."), (card.View, card.Text));
        backend.Control = Open;
        card.ControlChanged();
        Assert.Equal(OtherBoardView.OfferTable, card.View);
        // An older program than the one it is for.
        Assert.False(RemoteControl.Parse("""{"schema":1,"open":[{"function":"other-rk3588","from":"0.1.2"}]}"""u8.ToArray(), "0.1.1")!.IsOpen(RemoteControl.AnyRk3588));
        // Who has set it up can always take it out.
        (card, _) = await CardAsync(Is(PartState.Works, "table", false, true), RemoteControl.Empty);
        Assert.True(card.CanRemove);
        Assert.False(card.CanSetUp);
    }

    [Fact]
    public async Task SettingUpEndsWithTheRestartOrWithTheReason()
    {
        var (card, backend) = await CardAsync(Is(PartState.Missing));
        Assert.True(card.NeedsTable);
        backend.OtherBoardOutcome = new UpdateOutcome("drivers", "pkg_other_table", false);
        await card.SetUpAsync();
        Assert.Equal(("Error_pkg_other_table", OtherBoardView.OfferTable, false), (card.Result, card.View, card.IsWorking));
        backend.OtherBoardOutcome = new UpdateOutcome("drivers", "install_failed", true);
        await card.SetUpAsync();
        Assert.Equal("Error_install_failed ResultUndone", card.Result);
        backend.OtherBoardOutcome = new UpdateOutcome("drivers", "pkg_restart", false);
        await card.SetUpAsync();
        Assert.False(card.HasResult);
        backend.OtherBoardOutcome = null;
        await card.SetUpAsync();
        Assert.Contains("other board table", backend.Calls);
        Assert.Equal((OtherBoardView.WaitsSetUp, true, false), (card.View, card.NeedsRestart, card.HasResult));
        (card, backend) = await CardAsync(Is(PartState.NoDriver));
        await card.SetUpAsync();
        Assert.Contains("other board plain", backend.Calls);
    }

    private sealed class Steps(Action<UpdateProgress> action) : IProgress<UpdateProgress>
    {
        public void Report(UpdateProgress value) => action(value);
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

    public void Dispose() => _rig.Dispose();
}
