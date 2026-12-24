// SPDX-License-Identifier: GPL-2.0-only
using System.Net;
using System.Security.Cryptography;
using System.Text;
using RockchipTools.Core.Firmware;
using Xunit;

namespace RockchipTools.Core.Tests;

// Answers every request from a table of URL to body.
internal sealed class FakeHandler(Dictionary<string, byte[]> pages) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var url = request.RequestUri!.ToString();
        var key = pages.Keys.FirstOrDefault(k => url.StartsWith(k, StringComparison.Ordinal));
        return Task.FromResult(key is null
            ? new HttpResponseMessage(HttpStatusCode.NotFound)
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(pages[key]) });
    }
}

public class FirmwareUpdateTests
{
    private const string Api = "https://api.github.com/repos/gahingwoo/edk2-rk3576/releases";
    private const string Dl = "https://example.invalid/";
    private static readonly byte[] Image = Encoding.ASCII.GetBytes("fake firmware image");
    private static readonly Guid FwClass = Guid.Parse("11111111-2222-3333-4444-555555555555");

    private static string Hash(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    private static BoardIdentity Board(string version = "0.6.2", bool esrt = false, bool emmc = false,
        uint status = 0, string id = "tspi3m") =>
        new(id, "RK3576", version, 0x00060200,
            esrt ? [new EsrtEntry(FwClass, 1, 0x00060200, 0, 0x00060200, status)] : [], emmc);

    private static string Release(string tag, params string[] assets) =>
        "{\"tag_name\":\"" + tag + "\",\"draft\":false,\"prerelease\":false,\"assets\":[" +
        string.Join(",", assets.Select(a =>
            "{\"name\":\"" + a + "\",\"size\":" + Image.Length + ",\"browser_download_url\":\"" + Dl + tag + "/" + a + "\"}")) +
        "]}";

    private static (FirmwareUpdater, FakeFirmwareHelper) Make(
        BoardIdentity? board, string[] releases, Dictionary<string, byte[]>? files = null)
    {
        var pages = files ?? [];
        pages[Api] = Encoding.UTF8.GetBytes("[" + string.Join(",", releases) + "]");
        var helper = new FakeFirmwareHelper();
        return (new FirmwareUpdater(new FakeBoardProbe(board), new GitHubReleaseSource(new FakeHandler(pages)), helper),
            helper);
    }

    private static Dictionary<string, byte[]> Files(string tag, string asset, string sumsText) => new()
    {
        [Dl + tag + "/" + asset] = Image,
        [Dl + tag + "/SHA256SUMS"] = Encoding.ASCII.GetBytes(sumsText),
    };

    private static string TempFolder() =>
        Path.Combine(Path.GetTempPath(), "rockchip-tools-test-" + Guid.NewGuid().ToString("N"));

    [Theory]
    [InlineData("v0.7.0", 0, 7, 0, null)]
    [InlineData("0.6.2", 0, 6, 2, null)]
    [InlineData("0.3.0-tspi3m.1", 0, 3, 0, "tspi3m.1")]
    public void ParsesTags(string tag, int major, int minor, int patch, string? pre)
    {
        Assert.True(FirmwareVersion.TryParse(tag, out var v));
        Assert.Equal(new FirmwareVersion(major, minor, patch, pre), v);
    }

    [Theory]
    [InlineData("")]
    [InlineData("nightly")]
    [InlineData("1")]
    [InlineData("1.x.0")]
    public void RejectsBadTags(string tag) => Assert.False(FirmwareVersion.TryParse(tag, out _));

    [Fact]
    public void PreReleaseIsOlderThanRelease()
    {
        FirmwareVersion.TryParse("0.7.0-rc1", out var rc);
        FirmwareVersion.TryParse("0.7.0", out var final);
        FirmwareVersion.TryParse("0.6.9", out var old);
        Assert.True(rc.CompareTo(final) < 0);
        Assert.True(rc.CompareTo(old) > 0);
    }

    [Theory]
    [InlineData("v0.7.0", UpdateState.UpdateAvailable)]
    [InlineData("v0.6.2", UpdateState.UpToDate)]
    [InlineData("v0.6.0", UpdateState.UpToDate)]
    public async Task ComparesWithNewestRelease(string tag, UpdateState expected)
    {
        var (updater, _) = Make(Board(), [Release(tag, "tspi3m_UEFI.img", "SHA256SUMS")]);
        var plan = await updater.CheckAsync();
        Assert.Equal(expected, plan!.State);
    }

    [Fact]
    public async Task SkipsPreReleaseUnlessAsked()
    {
        string[] releases =
        [
            Release("0.8.0-tspi3m.1", "tspi3m_UEFI.img", "SHA256SUMS"),
            Release("v0.7.0", "tspi3m_UEFI.img", "SHA256SUMS"),
        ];
        var (updater, _) = Make(Board(), releases);
        Assert.Equal("v0.7.0", (await updater.CheckAsync())!.Release!.Tag);
        Assert.Equal("0.8.0-tspi3m.1", (await updater.CheckAsync(includePreRelease: true))!.Release!.Tag);
    }

    [Fact]
    public async Task NoReleaseForOtherBoard()
    {
        var (updater, _) = Make(Board(), [Release("v0.7.0", "rock4d_UEFI.img", "SHA256SUMS")]);
        Assert.Equal(UpdateState.NoRelease, (await updater.CheckAsync())!.State);
    }

    [Fact]
    public async Task UnknownMachineGivesNoPlan()
    {
        var (updater, _) = Make(null, []);
        Assert.Null(await updater.CheckAsync());
    }

    [Theory]
    [InlineData(false, true, FirmwarePath.DirectWrite)]
    [InlineData(true, false, FirmwarePath.DirectWrite)]
    [InlineData(true, true, FirmwarePath.Capsule)]
    public async Task ChoosesPath(bool esrt, bool capsuleAsset, FirmwarePath expected)
    {
        string[] assets = capsuleAsset
            ? ["tspi3m_UEFI.img", "tspi3m_capsule.zip", "SHA256SUMS"]
            : ["tspi3m_UEFI.img", "SHA256SUMS"];
        var (updater, _) = Make(Board(esrt: esrt), [Release("v0.7.0", assets)]);
        Assert.Equal(expected, (await updater.CheckAsync())!.Path);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DirectWriteWarnsOnSameEmmc(bool emmc)
    {
        var (updater, _) = Make(Board(emmc: emmc), [Release("v0.7.0", "tspi3m_UEFI.img", "SHA256SUMS")]);
        Assert.Equal(emmc, (await updater.CheckAsync())!.WarnSameEmmc);
    }

    [Fact]
    public async Task DownloadsAndVerifies()
    {
        var files = Files("v0.7.0", "tspi3m_UEFI.img", Hash(Image) + "  tspi3m_UEFI.img\n");
        var (updater, _) = Make(Board(), [Release("v0.7.0", "tspi3m_UEFI.img", "SHA256SUMS")], files);
        var plan = await updater.CheckAsync();
        var stages = new List<FirmwareStage>();
        var folder = TempFolder();
        try
        {
            var path = await updater.DownloadAsync(plan!, folder, new SyncProgress(p => stages.Add(p.Stage)));
            Assert.Equal(Image, File.ReadAllBytes(path));
            Assert.Contains(FirmwareStage.Downloading, stages);
            Assert.Contains(FirmwareStage.Verifying, stages);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }

    [Theory]
    [InlineData("missing", "no_checksums")]
    [InlineData("noline", "no_checksum_line")]
    [InlineData("wrong", "checksum_mismatch")]
    public async Task RefusesBadChecksum(string kind, string code)
    {
        var sums = kind == "wrong"
            ? new string('0', 64) + "  tspi3m_UEFI.img\n"
            : Hash(Image) + "  rock4d_UEFI.img\n";
        var files = Files("v0.7.0", "tspi3m_UEFI.img", sums);
        string[] assets = kind == "missing" ? ["tspi3m_UEFI.img"] : ["tspi3m_UEFI.img", "SHA256SUMS"];
        var (updater, _) = Make(Board(), [Release("v0.7.0", assets)], files);
        var plan = await updater.CheckAsync();
        var folder = TempFolder();
        try
        {
            var e = await Assert.ThrowsAsync<FirmwareRefusedException>(() => updater.DownloadAsync(plan!, folder));
            Assert.Equal(code, e.Code);
            Assert.False(File.Exists(Path.Combine(folder, "tspi3m_UEFI.img")));
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }

    [Fact]
    public async Task RefusesImageOfOtherBoard()
    {
        var (updater, _) = Make(Board(), [Release("v0.7.0", "tspi3m_UEFI.img", "SHA256SUMS")]);
        var plan = await updater.CheckAsync();
        var wrong = plan! with { Asset = new ReleaseAsset("rock4d_UEFI.img", Dl + "x", 1) };
        var e = await Assert.ThrowsAsync<FirmwareRefusedException>(() => updater.DownloadAsync(wrong, TempFolder()));
        Assert.Equal("wrong_board", e.Code);
    }

    [Fact]
    public async Task CapsuleFailureOffersDirectWriteAndDoesNotWrite()
    {
        var (updater, helper) = Make(Board(esrt: true, emmc: true),
            [Release("v0.7.0", "tspi3m_UEFI.img", "tspi3m_capsule.zip", "SHA256SUMS")]);
        helper.CapsuleFails = true;
        var plan = await updater.CheckAsync();
        var result = await updater.ApplyAsync(plan!, "firmware.inf");
        Assert.Equal(ApplyOutcome.CapsuleFailedDirectWriteOffered, result.Outcome);
        Assert.False(result.RestartNeeded);
        Assert.Single(helper.Calls);

        var second = FirmwareUpdater.ToDirectWrite(plan!);
        Assert.True(second.WarnSameEmmc);
        Assert.Equal("tspi3m_UEFI.img", second.Asset!.Name);
        var written = await updater.ApplyAsync(second, "tspi3m_UEFI.img");
        Assert.Equal(ApplyOutcome.Installed, written.Outcome);
        Assert.Equal("write tspi3m tspi3m_UEFI.img", helper.Calls[1]);
    }

    [Fact]
    public async Task DirectWriteFailureIsFailed()
    {
        var (updater, helper) = Make(Board(), [Release("v0.7.0", "tspi3m_UEFI.img", "SHA256SUMS")]);
        helper.DirectWriteFails = true;
        var result = await updater.ApplyAsync((await updater.CheckAsync())!, "tspi3m_UEFI.img");
        Assert.Equal(ApplyOutcome.Failed, result.Outcome);
    }

    [Fact]
    public void StatusTextForEveryValue()
    {
        var seen = new HashSet<string>();
        for (uint status = 0; status <= 8; status++)
        {
            var text = LastAttemptText.For(status);
            Assert.False(string.IsNullOrWhiteSpace(text.English));
            Assert.False(string.IsNullOrWhiteSpace(text.Chinese));
            Assert.True(seen.Add(text.English));
        }
        Assert.True(LastAttemptText.IsSuccess(0));
        Assert.False(LastAttemptText.IsSuccess(1));
        Assert.Contains("99", LastAttemptText.For(99).English);
        Assert.Contains("99", LastAttemptText.For(99).Chinese);
    }

    [Fact]
    public void StatusTextFromEsrt()
    {
        Assert.Null(LastAttemptText.For(Board(esrt: false)));
        Assert.Equal(LastAttemptText.For(5), LastAttemptText.For(Board(esrt: true, status: 5)));
    }

    private sealed class SyncProgress(Action<FirmwareProgress> action) : IProgress<FirmwareProgress>
    {
        public void Report(FirmwareProgress value) => action(value);
    }
}
