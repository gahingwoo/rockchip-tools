// SPDX-License-Identifier: GPL-2.0-only
using RockchipTools.Core.Update;
using RockchipTools.Core.ViewModels;

namespace RockchipTools.Core.Tests;

public sealed class FixesTests
{
    private sealed class KeyTexts : IUpdateTexts
    {
        public string Get(string key) => key;
    }

    private static string Json(string status, string found) =>
        "{\"schema\":1,\"status\":\"" + status + "\",\"exitCode\":7,\"restartNeeded\":false,\"found\":" + found + ",\"message\":\"m\"}";

    [Theory]
    [InlineData("needs-fix", "[\"files-missing\",\"device-error\"]", "files-missing")]
    [InlineData("needs-fix", "\"device-error\"", "device-error")]
    [InlineData("needs-fix", "[\"driver-missing\"]", "driver-missing")]
    [InlineData("needs-fix", "[\"radio-off\"]", null)]
    [InlineData("needs-fix", "[\"service-off\",\"device-disabled\"]", null)]
    [InlineData("ok", "[]", null)]
    [InlineData("no-chip", "null", null)]
    public void OnlyWhatIsReallyBrokenIsAProblem(string status, string found, string? problem)
    {
        var r = WifiReport.Parse(Json(status, found))!;
        Assert.Equal(problem, r.Problem);
        Assert.Equal(problem is not null, r.IsBroken);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("no json")]
    [InlineData("{\"schema\":2,\"status\":\"ok\"}")]
    public void AnotherAnswerIsNone(string? json) => Assert.Null(WifiReport.Parse(json));

    [Fact]
    public async Task OverviewShowsTheProblemThenTheResult()
    {
        var b = new FakeBackend();
        var vm = new FixesViewModel(b, new KeyTexts(), "zh-CN");
        await vm.LoadAsync();
        Assert.Equal("Wifi_files-missing", vm.WifiProblem);
        await vm.FixWifiAsync();
        Assert.False(vm.HasWifiProblem);
        Assert.StartsWith("Wi-Fi works", vm.Result);
        Assert.Contains("wifi fix zh-CN", b.Calls);
        Assert.False(vm.IsFixing);
    }

    [Fact]
    public async Task AFixWithoutAnAnswerSaysSoAndKeepsTheProblem()
    {
        var b = new FakeBackend { WifiResult = null };
        var vm = new FixesViewModel(b, new KeyTexts(), "en");
        await vm.LoadAsync();
        await vm.FixWifiAsync();
        Assert.Equal("Error_fix_no_answer", vm.Result);
        Assert.True(vm.HasWifiProblem);
    }

    [Fact]
    public async Task TheHelperRunsTheScriptBesideItAndPassesItsAnswerOn()
    {
        using var rig = new Rig();
        File.WriteAllText(Path.Combine(rig.Root, WifiFix.Script), "");
        rig.Wifi = new WifiFix(rig.Runner, rig.Root, rig.Root);
        rig.Runner.OnRun = (_, _, line) => { line("noise"); line(Json("fixed", "[\"files-missing\"]")); return 0; };
        await using var client = new HelperClient(await rig.Helper.StartAsync(default));
        var r = WifiReport.Parse(await client.FixAsync("wifi", "zh-CN & calc"));
        Assert.True(r!.Worked);
        Assert.EndsWith("woa-wifi-fix.ps1\" -Json -Lang en", Assert.Single(rig.Runner.Calls));
        Assert.Null(await client.FixAsync("format_c", "en"));
        Assert.Single(rig.Runner.Calls);
    }
}
