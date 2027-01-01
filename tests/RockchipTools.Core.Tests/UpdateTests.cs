// SPDX-License-Identifier: GPL-2.0-only
using System.Security.Cryptography;
using System.Text;
using RockchipTools.Core.Update;

namespace RockchipTools.Core.Tests;

public class ReleaseVersionTests
{
    [Theory]
    [InlineData("v0.7.0", "0.7.0")]
    [InlineData("0.6", "0.6.0")]
    [InlineData("v1.1-tspi4m.2", "1.1.0-tspi4m.2")]
    [InlineData("0.1.0-ci.45+abc", "0.1.0-ci.45")]
    public void Parses(string text, string expected) => Assert.Equal(expected, ReleaseVersion.Parse(text)?.ToString());

    [Theory]
    [InlineData("")]
    [InlineData("ci")]
    [InlineData("0.7.0-")]
    [InlineData("1.2.3.4")]
    [InlineData("1..2")]
    [InlineData("99999999999.0.0")]
    [InlineData("1.0-a/../b")]
    public void Refuses(string text) => Assert.Null(ReleaseVersion.Parse(text));

    [Theory]
    [InlineData("0.3.0-tspi3m.10", "0.3.0-tspi3m.2")]
    [InlineData("0.7.0-rc10", "0.7.0-rc2")]
    [InlineData("0.7.0", "0.7.0-rc2")]
    [InlineData("0.7.0-rc1", "0.6.9")]
    [InlineData("0.1.0-ci.100", "0.1.0-ci.99")]
    public void Orders(string newer, string older) =>
        Assert.True(ReleaseVersion.Parse(newer)!.CompareTo(ReleaseVersion.Parse(older)) > 0);

    [Theory]
    [InlineData("rk3576-TaishanPi3M-0.7.0", "0.7.0")]
    [InlineData("rk3576-CM5IO-0.8.0-rc1", "0.8.0-rc1")]
    [InlineData("v1.1-tspi4m.2", "1.1.0-tspi4m.2")]
    [InlineData("something else", null)]
    public void ReadsFirmwareText(string text, string? expected) =>
        Assert.Equal(expected, ReleaseVersion.ParseFirmware(text)?.ToString());

    [Fact]
    public void ABoardSuffixIsNoPreRelease()
    {
        Assert.False(ReleaseVersion.Parse("v2.3-tspi1m.4")!.IsPreRelease);
        Assert.True(ReleaseVersion.Parse("0.1.0-ci.4")!.IsPreRelease);
        Assert.True(ReleaseVersion.Parse("0.1.0-rc4")!.IsPreRelease);
    }
}

public class CatalogTests
{
    private const string Manifest =
        """{"schema":1,"issued":"2026-12-24T00:00:00Z","releases":[{"repo":"gahingwoo/woa-rockchip","tag":"0.8.3","prerelease":false,"assets":[{"name":"rockchip-tools-arm64-0.8.3.zip","size":5,"sha256":"SHA"}]},{"repo":"somebody/else","tag":"9.9.9","assets":[]}]}""";

    private static (byte[] Manifest, byte[] Signature, string Key) Signed()
    {
        using var ec = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var m = Encoding.UTF8.GetBytes(Manifest.Replace("SHA", new string('a', 64)));
        var sig = Encoding.ASCII.GetBytes(Convert.ToBase64String(
            ec.SignData(m, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence)));
        return (m, sig, Convert.ToBase64String(ec.ExportSubjectPublicKeyInfo()));
    }

    [Fact]
    public void ReadsASignedListAndOnlyKnownProjects()
    {
        var (m, sig, key) = Signed();
        var c = CatalogFormat.ReadSigned(m, sig, [key]);
        Assert.True(c.Signed);
        Assert.Equal("gahingwoo/woa-rockchip/releases/download/0.8.3/rockchip-tools-arm64-0.8.3.zip",
            Assert.Single(Assert.Single(c.Releases).Assets).Path);
    }

    [Fact]
    public void RefusesAChangedListAnotherKeyAndNoKey()
    {
        var (m, sig, key) = Signed();
        var other = Signed().Key;
        var changed = (byte[])m.Clone();
        changed[^20] ^= 1;
        Assert.Equal("bad_signature", Assert.Throws<UpdateException>(() => CatalogFormat.ReadSigned(changed, sig, [key])).Code);
        Assert.Equal("bad_signature", Assert.Throws<UpdateException>(() => CatalogFormat.ReadSigned(m, sig, [other])).Code);
        Assert.Equal("bad_signature", Assert.Throws<UpdateException>(() => CatalogFormat.ReadSigned(m, sig, [])).Code);
        Assert.Equal("bad_signature", Assert.Throws<UpdateException>(() => CatalogFormat.ReadSigned(m, "nonsense!"u8.ToArray(), [key])).Code);
    }

    [Fact]
    public void AFileWithoutAHashOrWithAPathIsNotOffered()
    {
        var c = CatalogFormat.ParseGitHub("gahingwoo/woa-rockchip", Encoding.UTF8.GetBytes(
            "[{\"tag_name\":\"1.0.0\",\"assets\":[{\"name\":\"a.zip\",\"size\":1,\"digest\":null}," +
            "{\"name\":\"../b.zip\",\"size\":1,\"digest\":\"sha256:" + new string('a', 64) + "\"}]}]"));
        Assert.Empty(Assert.Single(c).Assets);
    }

    [Theory]
    [InlineData("https://m.example/gh", "https://m.example/gh/")]
    [InlineData("http://m.example/", null)]
    [InlineData("https://user:pw@m.example/", null)]
    [InlineData("https://m.example/?u=", null)]
    [InlineData("file:///c:/x", null)]
    public void MirrorAddresses(string text, string? expected) => Assert.Equal(expected, Sources.CleanMirror(text));

    [Theory]
    [InlineData("https://github.com/a", "https://release-assets.githubusercontent.com/b", true)]
    [InlineData("https://github.com/a", "https://evil.example/b", false)]
    [InlineData("https://github.com/a", "http://github.com/b", false)]
    [InlineData("https://api.github.com/a", "https://release-assets.githubusercontent.com/b", false)]
    [InlineData("https://m.example/a", "https://cdn.example/b", true)]
    public void Redirects(string from, string to, bool ok) =>
        Assert.Equal(ok, UpdateHttp.MayRedirect(new Uri(from), new Uri(to)));
}

public sealed class DownloaderTests : IDisposable
{
    private const string Mirror = "https://mirror.example/gh/";
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "rktools-dl-" + Guid.NewGuid().ToString("N"));
    private readonly byte[] _data = RandomNumberGenerator.GetBytes(300_000);
    private readonly FakeNet _net = new();
    private readonly ReleaseAsset _asset;

    public DownloaderTests()
    {
        _asset = new ReleaseAsset("a.zip", "o/r/releases/download/1/a.zip", _data.Length, Rig.Sha(_data));
        _net.Files[UpdateHttp.GitHub + _asset.Path] = _data;
    }

    private Downloader Make() => new(new UpdateHttp(_net), _folder) { RetryDelay = TimeSpan.Zero };

    [Fact]
    public async Task GoesOnWhereItBroke()
    {
        _net.BreakAfter.Enqueue(100_000);
        var path = await Make().GetAsync(_asset, [UpdateHttp.GitHub], null, default);
        Assert.Equal(_data, File.ReadAllBytes(path));
        Assert.Equal(new long?[] { null, 100_000 }, _net.Requests.Select(r => r.From));
    }

    [Fact]
    public async Task GoesOnInTheNextRun()
    {
        for (var i = 0; i < 3; i++) _net.BreakAfter.Enqueue(50_000);
        Assert.Equal("offline", (await Assert.ThrowsAsync<UpdateException>(
            () => Make().GetAsync(_asset, [UpdateHttp.GitHub], null, default))).Code);
        _net.Requests.Clear();
        var path = await Make().GetAsync(_asset, [UpdateHttp.GitHub], null, default);
        Assert.Equal(150_000, Assert.Single(_net.Requests).From);
        Assert.Equal(_data, File.ReadAllBytes(path));
    }

    [Fact]
    public async Task AServerWithoutRangesStartsAgain()
    {
        _net.IgnoreRanges = true;
        _net.BreakAfter.Enqueue(100_000);
        Assert.Equal(_data, File.ReadAllBytes(await Make().GetAsync(_asset, [UpdateHttp.GitHub], null, default)));
    }

    [Fact]
    public async Task WrongBytesAreRefusedAndLeaveNoFile()
    {
        _net.Files[UpdateHttp.GitHub + _asset.Path] = RandomNumberGenerator.GetBytes(_data.Length);
        Assert.Equal("hash_mismatch", (await Assert.ThrowsAsync<UpdateException>(
            () => Make().GetAsync(_asset, [UpdateHttp.GitHub], null, default))).Code);
        Assert.Empty(Directory.GetFiles(_folder));
    }

    [Fact]
    public async Task AMirrorHelpsWhenGitHubIsDead()
    {
        _net.DeadHosts.Add("github.com");
        _net.Files[Mirror + _asset.Path] = _data;
        Assert.Equal(_data, File.ReadAllBytes(await Make().GetAsync(_asset, [UpdateHttp.GitHub, Mirror], null, default)));
    }

    [Fact]
    public async Task AMirrorWithOtherBytesIsNotBelieved()
    {
        _net.DeadHosts.Add("github.com");
        _net.Files[Mirror + _asset.Path] = RandomNumberGenerator.GetBytes(_data.Length);
        Assert.Equal("hash_mismatch", (await Assert.ThrowsAsync<UpdateException>(
            () => Make().GetAsync(_asset, [UpdateHttp.GitHub, Mirror], null, default))).Code);
    }

    [Fact]
    public async Task ALongerFileIsStopped()
    {
        _net.Files[UpdateHttp.GitHub + _asset.Path] = [.. _data, 1];
        Assert.Equal("not_there", (await Assert.ThrowsAsync<UpdateException>(
            () => Make().GetAsync(_asset, [UpdateHttp.GitHub], null, default))).Code);
    }

    [Fact]
    public async Task CancelStopsIt()
    {
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Make().GetAsync(_asset, [UpdateHttp.GitHub], null, cancel.Token));
        Assert.False(File.Exists(Make().PathOf(_asset)));
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }
}

public sealed class UpdateServiceTests : IDisposable
{
    private const string Woa = "gahingwoo/woa-rockchip";
    private static readonly byte[] OldInf = Rig.Inf("gpu", "12/01/2026", "3.0.0.1");
    private static readonly byte[] NewInf = Rig.Inf("gpu", "12/20/2026", "3.0.0.2");
    private static readonly byte[] SameInf = Rig.Inf("gpio", "12/01/2026", "1.0.0.0");

    private readonly Rig _rig = new();

    private void PublishDrivers(string version = "0.8.3")
    {
        _rig.Driver("oem1.inf", "maliwddm.inf", OldInf);
        _rig.Driver("oem2.inf", "rk3xgpio.inf", SameInf);
        _rig.Driver("oem3.inf", "stranger.inf", Rig.Inf("s", "01/01/2025", "1.0"));
        _rig.Release(Woa, version, false, ($"rockchip-drivers-arm64-{version}.zip",
            Rig.DriverZip(version, ("maliwddm", NewInf), ("rk3xgpio", SameInf))));
    }

    private static UpdateItem Item(UpdateOverview o, string id) => o.Items.Single(i => i.Id == id);

    private static Dictionary<string, string> Want(string id, string version) => new() { [id] = version };

    [Fact]
    public async Task ComparesTheInstalledDriversWithThePackage()
    {
        PublishDrivers();
        var o = await _rig.Service().GetAsync(CheckMode.Now, default);
        Assert.Null(o.Error);
        var d = Item(o, "drivers");
        Assert.Equal((UpdateStatus.Available, "2026-12-01", "0.8.3", 1), (d.Status, d.Installed, d.Available, d.Changes));
        var g = Item(o, "graphics");
        Assert.Equal((UpdateStatus.Available, "3.0.0.1", "3.0.0.2"), (g.Status, g.Installed, g.Available));
        // Only small pieces of the zip were read.
        Assert.DoesNotContain(_rig.Net.Requests, r => r.Url.EndsWith(".zip", StringComparison.Ordinal) && r.From is null);
    }

    [Fact]
    public async Task TheSameDriversAreUpToDate()
    {
        PublishDrivers();
        _rig.Driver("oem1.inf", "maliwddm.inf", NewInf);
        var d = Item(await _rig.Service().GetAsync(CheckMode.Now, default), "drivers");
        Assert.Equal((UpdateStatus.UpToDate, "0.8.3"), (d.Status, d.Installed));
    }

    [Fact]
    public async Task APartWithoutADriverIsNotUpToDate()
    {
        // The package has an NPU driver and Windows has none.
        _rig.Driver("oem1.inf", "maliwddm.inf", NewInf);
        _rig.Release(Woa, "0.8.3", false, ("rockchip-drivers-arm64-0.8.3.zip",
            Rig.DriverZip("0.8.3", ("maliwddm", NewInf), ("rknpu", Rig.Inf("npu", "12/20/2026", "1.0.0.1")))));
        var o = await _rig.Service().GetAsync(CheckMode.Now, default);
        var npu = Item(o, "npu");
        Assert.Equal((UpdateStatus.NotInstalled, null, "1.0.0.1", 1), (npu.Status, npu.Installed, npu.Available, npu.Changes));
        // The drivers bring it, as before.
        Assert.Equal((UpdateStatus.Available, 1), (Item(o, "drivers").Status, Item(o, "drivers").Changes));
        Assert.Equal(UpdateStatus.UpToDate, Item(o, "graphics").Status);
    }

    [Fact]
    public async Task APartThatThePackageLeavesOutIsNotUpToDateEither()
    {
        PublishDrivers();
        var npu = Item(await _rig.Service().GetAsync(CheckMode.Now, default), "npu");
        Assert.Equal((UpdateStatus.NotInstalled, null, null), (npu.Status, npu.Installed, npu.Available));
    }

    // Which of the two the USB 2.0 host runs, when an older one of ours is staged.
    [Theory]
    [InlineData("theirs", UpdateStatus.UpToDate, 0)]
    [InlineData("ours", UpdateStatus.Available, 1)]
    [InlineData("none", UpdateStatus.Available, 1)]
    public async Task AnOutrankedUsbDriverIsNoUpdate(string runs, UpdateStatus status, int changes)
    {
        _rig.Driver("oem1.inf", "rkcp0d20-ehci.inf", Rig.Inf("ehci", "12/01/2026", "1.0.269.0"), runs == "ours");
        if (runs == "theirs") _rig.Driver("oem2.inf", "usbehci_nointerlocked.inf", Rig.Inf("wp", "01/01/2025", "20.45.42.231"));
        _rig.Release(Woa, "0.9.5", false, ("rockchip-drivers-arm64-0.9.5.zip",
            Rig.DriverZip("0.9.5", ("rkcp0d20-ehci", Rig.Inf("ehci", "12/30/2026", "1.0.325.0")))));
        var s = _rig.Service();
        var d = Item(await s.GetAsync(CheckMode.Now, default), "drivers");
        Assert.Equal((status, changes), (d.Status, d.Changes));
        Assert.Equal(changes, Assert.Single((await s.PreviewAsync(["drivers"], default)).Items).Drivers.Count);
    }

    [Fact]
    public async Task NewerDriversThanThePackageAreNoUpdate()
    {
        PublishDrivers();
        _rig.Driver("oem1.inf", "maliwddm.inf", Rig.Inf("gpu", "12/22/2026", "1.0.0.0"));
        Assert.Equal(UpdateStatus.UpToDate, Item(await _rig.Service().GetAsync(CheckMode.Now, default), "drivers").Status);
    }

    [Fact]
    public async Task StagedDriversWaitForTheRestart()
    {
        PublishDrivers();
        _rig.Driver("oem9.inf", "maliwddm.inf", NewInf, inUse: false);
        Assert.Equal(UpdateStatus.RestartPending, Item(await _rig.Service().GetAsync(CheckMode.Now, default), "drivers").Status);
    }

    [Fact]
    public async Task OfflineSaysSoAndKeepsWhatWasKnown()
    {
        PublishDrivers();
        var s = _rig.Service();
        await s.GetAsync(CheckMode.Now, default);
        _rig.Net.DeadHosts.UnionWith(["api.github.com", "github.com"]);
        var o = await s.GetAsync(CheckMode.Now, default);
        Assert.Equal("offline", o.Error);
        Assert.Equal(UpdateStatus.Available, Item(o, "drivers").Status);
    }

    [Fact]
    public async Task ChecksOnceADayAndNotWhenTurnedOff()
    {
        var s = _rig.Service();
        await s.GetAsync(CheckMode.IfDue, default);
        var n = _rig.Net.Requests.Count;
        Assert.True(n > 0);
        _rig.Now += TimeSpan.FromHours(23);
        await s.GetAsync(CheckMode.IfDue, default);
        Assert.Equal(n, _rig.Net.Requests.Count);
        s.Options = s.Options with { AutoCheck = false };
        _rig.Now += TimeSpan.FromHours(2);
        await s.GetAsync(CheckMode.IfDue, default);
        Assert.Equal(n, _rig.Net.Requests.Count);
        s.Options = s.Options with { AutoCheck = true };
        await s.GetAsync(CheckMode.IfDue, default);
        Assert.True(_rig.Net.Requests.Count > n);
    }

    // In 0.1.0 the pages waited for the look for updates of the start, and so
    // for GitHub: half a minute where it does not answer.
    [Fact]
    public async Task WhatIsKnownDoesNotWaitForTheNetwork()
    {
        PublishDrivers();
        await _rig.Service().GetAsync(CheckMode.Now, default);
        _rig.Now += TimeSpan.FromHours(25);
        var answer = new TaskCompletionSource();
        _rig.Net.Silence = answer.Task;
        var s = _rig.Service();
        var check = s.GetAsync(CheckMode.IfDue, default);
        var o = await s.GetAsync(CheckMode.Cached, default).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(check.IsCompleted);
        Assert.Equal(UpdateStatus.Available, Item(o, "drivers").Status);
        answer.SetResult();
        Assert.True((await check).CheckedAt > o.CheckedAt);
        Assert.Equal((await check).CheckedAt, (await s.GetAsync(CheckMode.Cached, default)).CheckedAt);
    }

    [Fact]
    public void AnInfIsReadAgainOnlyWhenItChanged()
    {
        PublishDrivers();
        var memory = new InfMemory();
        IReadOnlyList<InstalledDriver> Read() =>
            InstalledDrivers.Read(_rig.Registry, _rig.Machine.InfFolder, _rig.Machine.DriverStore, memory);
        var first = Read();
        Assert.Equal(3, first.Count);
        Assert.Equal(first, Read());
        Assert.Equal(first, _rig.Machine.Drivers());
        _rig.Driver("oem1.inf", "maliwddm.inf", NewInf);
        File.SetLastWriteTimeUtc(Path.Combine(_rig.Machine.InfFolder, "oem1.inf"), new DateTime(2027, 1, 1));
        File.SetLastWriteTimeUtc(Path.Combine(_rig.Machine.DriverStore, "maliwddm.inf_arm64_oem1", "maliwddm.inf"), new DateTime(2027, 1, 1));
        Assert.Equal(Rig.Sha(NewInf), Read().Single(d => d.Oem == "oem1.inf").Sha256);
    }

    [Fact]
    public void OnlyDriversOfOurDevicesAreOurs()
    {
        _rig.Driver("oem1.inf", "a.inf", "%d% = Install, ACPI\\RKCP3576\r\n"u8.ToArray());
        _rig.Driver("oem2.inf", "b.inf", "%d% = Install, ACPI\\OTHER\r\n"u8.ToArray());
        _rig.Driver("oem3.inf", "c.inf", [0xff, 0xfe, .. System.Text.Encoding.Unicode.GetBytes("ACPI\\RKCP0D20")]);
        Assert.Equal(["a.inf", "c.inf"], _rig.Machine.Drivers().Where(d => d.IsForRockchip).Select(d => d.Inf).Order());
    }

    [Fact]
    public async Task PreReleasesOnlyWhenAskedFor()
    {
        _rig.Release(Products.AppRepo, "ci", true, ("rockchip-tools-0.1.1-ci.7-windows-arm64.zip", "x"u8.ToArray()));
        var s = _rig.Service();
        Assert.Equal(UpdateStatus.OnlyPreRelease, Item(await s.GetAsync(CheckMode.Now, default), "app").Status);
        s.Options = s.Options with { PreReleases = true };
        var app = Item(await s.GetAsync(CheckMode.Cached, default), "app");
        Assert.Equal((UpdateStatus.Available, "0.1.1-ci.7"), (app.Status, app.Available));
    }

    [Fact]
    public async Task InstallsDriversWithThePackagesOwnScript()
    {
        PublishDrivers();
        var s = _rig.Service();
        var preview = await s.PreviewAsyncAfterCheck(["graphics"]);
        Assert.Equal(new DriverRow("What maliwddm", "3.0.0.1", "3.0.0.2") { Dir = "maliwddm" },
            Assert.Single(Assert.Single(preview.Items).Drivers));
        var steps = new List<UpdateProgress>();
        var r = await s.InstallAsync(Want("drivers", "0.8.3"), new Sync(steps), default);
        Assert.Null(Assert.Single(r.Items).Error);
        Assert.True(r.RestartWindows);
        Assert.Contains("install.cmd\" /online tspi3m\"", Assert.Single(_rig.Runner.Calls));
        Assert.Contains(steps, p => p is { Step: "install", CanCancel: false });
        Assert.True(File.Exists(Path.Combine(_rig.Layout.Packages, "drivers", "install.cmd")));
        Assert.False(Directory.Exists(_rig.Layout.Work));
    }

    [Fact]
    public async Task AFailedDriverInstallTakesOutOnlyItsOwn()
    {
        PublishDrivers();
        File.WriteAllText(Path.Combine(_rig.Root, "expected.json"), "{\"package\":\"0.8.3\"}");
        _rig.Runner.OnRun = (_, args, _) =>
        {
            if (!args.Contains("/online")) return 0;
            _rig.Driver("oem10.inf", "maliwddm.inf", NewInf, inUse: false);
            // Something else came in at the same time.
            _rig.Driver("oem11.inf", "printer.inf", Rig.Inf("p", "01/01/2026", "1.0"), inUse: false);
            return 1;
        };
        var r = await _rig.Service().InstallAsync(Want("drivers", "0.8.3"), null, default);
        Assert.Equal(new UpdateOutcome("drivers", "install_failed", true), Assert.Single(r.Items));
        Assert.False(r.RestartWindows);
        Assert.Equal(new[] { "pnputil.exe /delete-driver oem10.inf", "schtasks.exe /delete /tn rk3576-drivers-verify /f" },
            _rig.Runner.Calls.Skip(1));
    }

    // install.cmd exits 3 when the chip is another one, or test signing is off.
    [Fact]
    public async Task ARefusedInstallHasNothingToTakeBack()
    {
        PublishDrivers();
        _rig.Runner.OnRun = (_, _, _) => 3;
        var r = await _rig.Service().InstallAsync(Want("drivers", "0.8.3"), null, default);
        Assert.Equal(new UpdateOutcome("drivers", "package_refused", false), Assert.Single(r.Items));
        Assert.False(r.RestartWindows);
        Assert.Single(_rig.Runner.Calls);
        Assert.False(Directory.Exists(Path.Combine(_rig.Layout.Packages, "drivers")));
    }

    [Fact]
    public async Task AFailedInstallLeavesADriverThatAServiceAlreadyUses()
    {
        PublishDrivers();
        _rig.Runner.OnRun = (_, args, _) =>
        {
            if (!args.Contains("/online")) return 0;
            _rig.Driver("oem10.inf", "maliwddm.inf", NewInf, inUse: false);
            _rig.Registry.SetString(RegistryPaths.Services + @"\dwcsdhc", "ImagePath",
                @"\SystemRoot\System32\DriverStore\FileRepository\maliwddm.inf_arm64_oem10\x.sys");
            return 1;
        };
        var r = await _rig.Service().InstallAsync(Want("drivers", "0.8.3"), null, default);
        Assert.Equal(new UpdateOutcome("drivers", "install_failed", false), Assert.Single(r.Items));
        Assert.Single(_rig.Runner.Calls);
    }

    // The window was told another hash than the helper finds by itself.
    [Fact]
    public async Task TheHelperBelievesOnlyItsOwnList()
    {
        PublishDrivers();
        using var other = new Rig();
        other.Release(Woa, "0.8.3", false, ("rockchip-drivers-arm64-0.8.3.zip",
            Rig.DriverZip("0.8.3", ("maliwddm", NewInf), ("rk3xgpio", OldInf))));
        _rig.HelperNet = other.Net;
        var r = await _rig.Service().InstallAsync(Want("drivers", "0.8.3"), null, default);
        Assert.Contains(Assert.Single(r.Items).Error, new[] { "hash_mismatch", "bad_transfer" });
        Assert.Empty(_rig.Runner.Calls);
    }

    [Fact]
    public async Task ADamagedDownloadInstallsNothing()
    {
        PublishDrivers();
        var s = _rig.Service();
        var url = _rig.Net.Files.Keys.Single(k => k.EndsWith(".zip", StringComparison.Ordinal));
        _rig.Net.Files[url] = (byte[])_rig.Net.Files[url].Clone();
        _rig.Net.Files[url][50] ^= 0xff;
        var r = await s.InstallAsync(Want("drivers", "0.8.3"), null, default);
        Assert.Equal("hash_mismatch", Assert.Single(r.Items).Error);
        Assert.Null(_rig.Helper.Server);
    }

    [Fact]
    public async Task NoRightsChangesNothing()
    {
        PublishDrivers();
        _rig.Helper.Refuse = true;
        var r = await _rig.Service().InstallAsync(Want("drivers", "0.8.3"), null, default);
        Assert.Equal("rights_refused", Assert.Single(r.Items).Error);
        Assert.Empty(_rig.Runner.Calls);
    }

    [Fact]
    public async Task CancelBeforeTheInstallStopsIt()
    {
        PublishDrivers();
        using var cancel = new CancellationTokenSource();
        var r = await _rig.Service().InstallAsync(Want("drivers", "0.8.3"),
            new Act(p => { if (p.Step is "send" or "rights") cancel.Cancel(); }), cancel.Token);
        Assert.Equal("cancelled", Assert.Single(r.Items).Error);
        Assert.Empty(_rig.Runner.Calls);
        Assert.False(r.RestartWindows);
    }

    private static byte[] AppZip(params string[] without) => Rig.Zip("rockchip-tools",
        new[] { "RockchipTools.exe", "rktool-helper.exe", "tools/setup/app-setup.ps1" }.Except(without).Select(f => (f, "x"u8.ToArray())));

    [Fact]
    public async Task TheProgramGoesBesideTheRunningOneAndRunsItsSetup()
    {
        _rig.Release(Products.AppRepo, "0.2.0", false, ("rockchip-tools-0.2.0-windows-arm64.zip", AppZip()));
        Directory.CreateDirectory(_rig.Layout.VersionFolder("0.0.9"));
        var r = await _rig.Service().InstallAsync(Want("app", "0.2.0"), null, default);
        Assert.Null(Assert.Single(r.Items).Error);
        Assert.True(r.RestartApp);
        var state = _rig.Layout.ReadState()!;
        Assert.Equal(("0.2.0", "0.1.0"), (state.Current, state.Previous));
        Assert.Equal(new[] { "0.1.0", "0.2.0" }, Directory.GetDirectories(_rig.Layout.Versions).Select(Path.GetFileName).Order());
        var call = Assert.Single(_rig.Runner.Calls);
        Assert.StartsWith("powershell.exe ", call);
        Assert.Contains(Path.Combine("0.2.0", "tools", "setup", "app-setup.ps1"), call);
        Assert.EndsWith("-Do Apply", call);
    }

    [Fact]
    public async Task AFailedSetupOfTheProgramGoesBackToTheOldVersion()
    {
        _rig.Layout.WriteState(new AppState("0.1.0", null, "x"));
        _rig.Release(Products.AppRepo, "0.2.0", false, ("rockchip-tools-0.2.0-windows-arm64.zip", AppZip()));
        _rig.Runner.OnRun = (_, a, _) => a.Contains("0.2.0") ? 1 : 0;
        var r = await _rig.Service().InstallAsync(Want("app", "0.2.0"), null, default);
        Assert.Equal(new UpdateOutcome("app", "install_failed", true), Assert.Single(r.Items));
        Assert.False(r.RestartApp);
        Assert.Equal("0.1.0", _rig.Layout.ReadState()!.Current);
        Assert.False(Directory.Exists(_rig.Layout.VersionFolder("0.2.0")));
        Assert.Contains(Path.Combine("0.1.0", "tools", "setup", "app-setup.ps1"), _rig.Runner.Calls[1]);
    }

    [Fact]
    public async Task APackageWithoutItsSetupIsRefused()
    {
        _rig.Release(Products.AppRepo, "0.2.0", false, ("rockchip-tools-0.2.0-windows-arm64.zip", AppZip("tools/setup/app-setup.ps1")));
        var r = await _rig.Service().InstallAsync(Want("app", "0.2.0"), null, default);
        Assert.Equal("bad_package", Assert.Single(r.Items).Error);
        Assert.Null(_rig.Layout.ReadState());
    }

    // The monitor and the NPU tools come with the program; the older bundle
    // of the same name is not offered beside it.
    [Fact]
    public async Task TheOldBundleIsNotOffered()
    {
        _rig.Release(Woa, "0.8.3", false, ("rockchip-tools-arm64-0.8.3.zip", "x"u8.ToArray()));
        var o = await _rig.Service().GetAsync(CheckMode.Now, default);
        Assert.Equal(new[] { "app", "drivers", "graphics", "npu", "charsiu", "firmware" }, o.Items.Select(i => i.Id));
        Assert.Equal(UpdateStatus.NoRelease, Item(o, "app").Status);
        Assert.Equal("bad_item", Assert.Single((await _rig.Service().InstallAsync(Want("tools", "0.8.3"), null, default)).Items).Error);
    }

    [Theory]
    [InlineData("LCKFB TaishanPi 1M", "RK3566", new[] { "app", "drivers", "graphics", "firmware" })]
    [InlineData("JLCLab (LCKFB) TaishanPi 4M", "RK3588", new[] { "app", "drivers", "graphics", "npu", "charsiu", "firmware" })]
    [InlineData("ArmSoM CM5-IO", "RK3576", new[] { "app", "drivers", "graphics", "npu", "charsiu", "firmware" })]
    [InlineData("Radxa ROCK 4D", "RK3576", new[] { "app", "drivers", "graphics", "npu", "charsiu", "firmware" })]
    [InlineData("Some PC", null, new[] { "app", "drivers" })]
    public async Task EachBoardSeesWhatItHas(string product, string? soc, string[] ids)
    {
        using var rig = new Rig(product, "1.0");
        Assert.Equal(soc, rig.Machine.Soc);
        var o = await rig.Service().GetAsync(CheckMode.Now, default);
        Assert.Equal(ids, o.Items.Select(i => i.Id));
        // The window says what the NPU is for; the graphics driver needs no remark.
        foreach (var i in o.Items.Where(i => i.Id is "graphics" or "npu")) Assert.Equal(i.Id == "npu" ? "npu" : null, i.Note);
    }

    [Fact]
    public async Task APackageThatLeavesItsFolderIsRefused()
    {
        _rig.Release(Products.AppRepo, "v0.2.0", false, ("rockchip-tools-0.2.0-windows-arm64.zip",
            Rig.Zip("", [("top/../../evil.exe", "w"u8.ToArray())])));
        var r = await _rig.Service().InstallAsync(Want("app", "0.2.0"), null, default);
        Assert.Equal("bad_package", Assert.Single(r.Items).Error);
        Assert.Null(_rig.Layout.ReadState());
    }

    // Its setup is for the whole computer: the helper runs it, from its own folder.
    [Theory]
    [InlineData(0, null)]
    [InlineData(2, "install_failed")]
    public async Task TheHelperInstallsCharsiuDesktop(int exit, string? error)
    {
        _rig.Release(Products.CharsiuRepo, "v0.4.0", false, ("charsiu-desktop_0.4.0_arm64-setup.exe", "x"u8.ToArray()));
        var from = "";
        _rig.Runner.OnRun = (file, _, _) => { from = file; return exit; };
        var r = await _rig.Service().InstallAsync(Want("charsiu", "0.4.0"), null, default);
        Assert.Equal(error, Assert.Single(r.Items).Error);
        Assert.Equal("charsiu-desktop_0.4.0_arm64-setup.exe /S", Assert.Single(_rig.Runner.Calls));
        Assert.StartsWith(_rig.Layout.Work, from);
        Assert.NotNull(_rig.Helper.Server);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CharsiuDesktopIsFoundForEverybodyAndForOneUser(bool everybody)
    {
        Assert.Null(_rig.Machine.CharsiuProgram);
        var folder = Path.Combine(_rig.Root, "Charsiu Desktop");
        var registry = everybody ? _rig.Registry : _rig.User;
        const string key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Charsiu Desktop";
        registry.SetString(key, "InstallLocation", $"\"{folder}\"");
        registry.SetString(key, "DisplayVersion", "0.4.1");
        // An entry whose program has gone is none.
        Assert.Null(_rig.Machine.CharsiuVersion);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "charsiu-desktop.exe"), "");
        Assert.Equal(("0.4.1", Path.Combine(folder, "charsiu-desktop.exe")), (_rig.Machine.CharsiuVersion, _rig.Machine.CharsiuProgram));
        _rig.Release(Products.CharsiuRepo, "v0.4.2", false, ("charsiu-desktop_0.4.2_arm64-setup.exe", "x"u8.ToArray()));
        var o = await _rig.Service().GetAsync(CheckMode.Now, default);
        var item = o.Items.Single(i => i.Id == "charsiu");
        Assert.Equal((UpdateStatus.Available, "0.4.1", "0.4.2"), (item.Status, item.Installed, item.Available));
    }

    public void Dispose() => _rig.Dispose();

    private sealed class Sync(List<UpdateProgress> list) : IProgress<UpdateProgress>
    {
        public void Report(UpdateProgress value) { lock (list) list.Add(value); }
    }

    private sealed class Act(Action<UpdateProgress> action) : IProgress<UpdateProgress>
    {
        public void Report(UpdateProgress value) => action(value);
    }
}

internal static class ServiceExtensions
{
    public static async Task<UpdatePreview> PreviewAsyncAfterCheck(this UpdateService s, IReadOnlyList<string> ids)
    {
        await s.GetAsync(CheckMode.Now, default);
        return await s.PreviewAsync(ids, default);
    }
}

public sealed class FirmwareTests
{
    private const string Fw = "gahingwoo/edk2-rk3576";
    private static readonly byte[] Image = "made-up firmware"u8.ToArray();

    // A signed list with one firmware for the 3M and one for the ROCK 4D.
    private static void PublishSigned(Rig rig, string version)
    {
        using var ec = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        rig.Keys.Add(Convert.ToBase64String(ec.ExportSubjectPublicKeyInfo()));
        var assets = new[] { $"TaishanPi3M-emmc-edk2-{version}.img", $"ROCK4D-spi-edk2-{version}.img" };
        foreach (var a in assets) rig.Net.Files[$"{UpdateHttp.GitHub}{Fw}/releases/download/{version}/{a}"] = Image;
        var m = Encoding.UTF8.GetBytes($$"""{"schema":1,"issued":"2026-12-24T00:00:00Z","releases":[{"repo":"{{Fw}}","tag":"{{version}}","prerelease":false,"assets":[{{string.Join(',',
            assets.Select(a => $"{{\"name\":\"{a}\",\"size\":{Image.Length},\"sha256\":\"{Rig.Sha(Image)}\"}}"))}}]}]}""");
        rig.Net.Files[UpdateHttp.GitHub + CatalogLoader.ManifestPath] = m;
        rig.Net.Files[UpdateHttp.GitHub + CatalogLoader.ManifestPath + ".sig"] = Encoding.ASCII.GetBytes(
            Convert.ToBase64String(ec.SignData(m, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence)));
    }

    // install.cmd points the disk driver's service at the new file; the device
    // keeps its old INF. What the service names is what runs.
    [Fact]
    public void ReadTakesTheDiskDriverFromItsService()
    {
        using var rig = new Rig();
        rig.Driver("oem2.inf", "dwcsdhc.inf", Rig.Inf("dwcsdhc", "12/14/2026", "22.44.52.232"));
        rig.Driver("oem42.inf", "dwcsdhc.inf", Rig.Inf("dwcsdhc", "12/25/2026", "10.49.16.491"), inUse: false);
        rig.Driver("oem5.inf", "rk3xgpio.inf", Rig.Inf("rk3xgpio", "12/14/2026", "1.0.0.0"));
        string Used(string inf) => InstalledDrivers.Read(rig.Registry, Path.Combine(rig.Root, "INF"), Path.Combine(rig.Root, "store"))
            .Single(d => d.Inf == inf && d.InUse).Oem;
        Assert.Equal("oem2.inf", Used("dwcsdhc.inf"));
        const string service = @"SYSTEM\CurrentControlSet\Services\dwcsdhc";
        rig.Registry.SetString(service, "ImagePath", @"\SystemRoot\System32\DriverStore\FileRepository\dwcsdhc.inf_arm64_oem42\dwcsdhc.sys");
        Assert.Equal("oem42.inf", Used("dwcsdhc.inf"));
        Assert.Equal("oem5.inf", Used("rk3xgpio.inf"));
        // a file this list does not know changes nothing
        rig.Registry.SetString(service, "ImagePath", @"\SystemRoot\System32\drivers\dwcsdhc.sys");
        Assert.Equal("oem2.inf", Used("dwcsdhc.inf"));
    }

    private static async Task<string?> Install(Rig rig, string version, bool on = true)
    {
        var s = new UpdateService(rig.Machine, new UpdateHttp(rig.Net), rig.Store, rig.Helper, rig.Keys, () => rig.Now)
        {
            RetryDelay = TimeSpan.Zero, WritesFirmware = on,
        };
        var r = await s.InstallAsync(new Dictionary<string, string> { ["firmware"] = version }, null, default);
        return Assert.Single(r.Items).Error;
    }

    [Fact]
    public async Task WithoutASignatureItIsNeverWritten()
    {
        using var rig = new Rig();
        rig.Release(Fw, "0.7.0", false, ("TaishanPi3M-emmc-edk2-0.7.0.img", Image));
        Assert.Equal("firmware_not_signed", await Install(rig, "0.7.0"));
        Assert.Empty(rig.Runner.Calls);
    }

    [Fact]
    public async Task TheSwitchIsOffByDefault()
    {
        using var rig = new Rig();
        PublishSigned(rig, "0.7.0");
        Assert.False(rig.Service().WritesFirmware);
        // An option file of a development build does not turn it on.
        Directory.CreateDirectory(rig.Store.Folder);
        File.WriteAllText(Path.Combine(rig.Store.Folder, "update-options.json"), "{\"firmware_write\":true}");
        Assert.Equal("firmware_off", await Install(rig, "0.7.0", on: false));
        var fw = (await rig.Service().GetAsync(CheckMode.Now, default)).Items.Single(i => i.Id == "firmware");
        Assert.Equal((UpdateStatus.Manual, "firmware_pc"), (fw.Status, fw.Note));
    }

    [Fact]
    public async Task ChecksThenWritesAndSavesTheOldOne()
    {
        using var rig = new Rig();
        PublishSigned(rig, "0.7.0");
        Assert.Null(await Install(rig, "0.7.0"));
        var tool = rig.Runner.Calls.Where(c => c.StartsWith("rockchip-firmware-update", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, tool.Count);
        Assert.EndsWith("--check", tool[0]);
        Assert.Contains("--backup", tool[1]);
        Assert.Contains("TaishanPi3M-emmc-edk2-0.7.0.img", tool[1]);
    }

    [Fact]
    public async Task ARefusedCheckWritesNothing()
    {
        using var rig = new Rig();
        PublishSigned(rig, "0.7.0");
        rig.Runner.OnRun = (_, a, _) => a.Contains("--check") ? 1 : 0;
        Assert.Equal("firmware_refused", await Install(rig, "0.7.0"));
        Assert.DoesNotContain(rig.Runner.Calls, c => c.Contains("--yes"));
    }

    [Fact]
    public async Task AnInterruptedWriteIsTriedAgainThenTheOldOneGoesBack()
    {
        using var rig = new Rig();
        PublishSigned(rig, "0.7.0");
        rig.Runner.OnRun = (_, a, _) => a.Contains("--yes") && a.Contains("0.7.0") ? 3 : 0;
        Assert.Equal("install_failed", await Install(rig, "0.7.0"));
        Assert.Equal(3, rig.Runner.Calls.Count(c => c.Contains("--yes")));
        Assert.Contains("old-firmware-", rig.Runner.Calls[^1]);
    }

    [Theory]
    [InlineData("Radxa ROCK 4D", "rk3576-ROCK4D-0.6.3", "firmware_needs_pc")]
    [InlineData("JLCLab (LCKFB) TaishanPi 3M", "rk3576-TaishanPi3M-0.7.0", "not_newer")]
    [InlineData("JLCLab (LCKFB) TaishanPi 3M", "rk3576-TaishanPi3M-0.8.0", "not_newer")]
    [InlineData("JLCLab (LCKFB) TaishanPi 3M", "vendor build", "firmware_unknown")]
    // Another board: its list has no file for it.
    [InlineData("ArmSoM CM5-IO", "rk3576-CM5IO-0.6.3", "not_in_list")]
    [InlineData("Some PC", "1.0", "bad_item")]
    public async Task RefusesTheWrongBoardAndOlderVersions(string product, string running, string code)
    {
        using var rig = new Rig(product, running);
        PublishSigned(rig, "0.7.0");
        Assert.Equal(code, await Install(rig, "0.7.0"));
        Assert.Empty(rig.Runner.Calls);
    }
}

public class StartPlanTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "rktools-start-" + Guid.NewGuid().ToString("N"));
    private static readonly AppState State = new("0.2.0", "0.1.0", "abc");
    private StartMarks Marks => new(_folder);

    [Fact]
    public void ANewVersionIsWatchedUntilItStartedOnce()
    {
        Assert.Equal(new StartPlan("0.2.0", true, "0.1.0", null), StartPlan.Make(State, Marks, _ => true));
        Marks.Set(StartPlan.Started, State);
        Assert.Equal(new StartPlan("0.2.0", false, null, null), StartPlan.Make(State, Marks, _ => true));
    }

    [Fact]
    public void AVersionThatFailedIsLeftOut()
    {
        Marks.Set(StartPlan.FailedMark, State);
        Assert.Equal(new StartPlan("0.1.0", false, null, "0.2.0"), StartPlan.Make(State, Marks, _ => true));
        // Installed again: a new chance.
        Assert.True(StartPlan.Make(State with { Id = "def" }, Marks, _ => true).Watch);
    }

    [Fact]
    public void WithoutAnOldVersionThereIsNoWayBack()
    {
        Assert.Equal(new StartPlan("0.2.0", false, null, null), StartPlan.Make(State with { Previous = null }, Marks, _ => true));
        Assert.Equal("0.2.0", StartPlan.Make(State, Marks, v => v == "0.2.0").Version);
        Assert.Equal("0.1.0", StartPlan.Make(State, Marks, v => v == "0.1.0").Version);
    }

    [Fact]
    public void OnlyThePlaceInProgramFilesCounts()
    {
        var pf = Path.Combine(_folder, "Program Files");
        Assert.NotNull(AppLayout.Of(Path.Combine(pf, "Rockchip Tools", "versions", "0.1.0") + Path.DirectorySeparatorChar, pf));
        Assert.Null(AppLayout.Of(Path.Combine(pf, "Other", "versions", "0.1.0"), pf));
        Assert.Null(AppLayout.Of(Path.Combine(_folder, "Rockchip Tools", "versions", "0.1.0"), pf));
        Assert.Null(AppLayout.Of(Path.Combine(pf, "Rockchip Tools"), pf));
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }
}
