// SPDX-License-Identifier: GPL-2.0-only
using RockchipTools.Core.Devices;
using RockchipTools.Core.Npu;
using RockchipTools.Core.Update;
using RockchipTools.Core.ViewModels;

namespace RockchipTools.Core.Tests;

public sealed class NpuTests : IDisposable
{
    private readonly string _home = Path.Combine(Path.GetTempPath(), "rktools-npu-" + Guid.NewGuid().ToString("N")[..12]);

    public void Dispose()
    {
        if (Directory.Exists(_home)) Directory.Delete(_home, true);
    }

    private string Put(string name, int bytes)
    {
        var file = Path.Combine(_home, name);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, new byte[bytes]);
        return file;
    }

    [Fact]
    public void AModelCountsWithWhatBelongsToIt()
    {
        var charsiu = Charsiu.Of(_ => null, Path.GetDirectoryName(_home)!);
        Assert.Equal(Path.Combine(Path.GetDirectoryName(_home)!, "charsiu", "models"), charsiu.Folder);
        charsiu = Charsiu.Of(n => n == "CHARSIU_HOME" ? _home : "", "nowhere");
        Assert.Empty(charsiu.Models());
        var b = Put(Path.Combine("models", "b.gguf"), 100);
        Put(Path.Combine("models", "mmproj-b.gguf"), 7);
        // The only one is what charsiu takes.
        Assert.Equal(new NpuModel("b", b, 100, true), Assert.Single(charsiu.Models()));
        Put(Path.Combine("models", "b.gguf.wcache"), 20);
        // The RK3576 keeps the packed weights too.
        Put(Path.Combine("models", "b.gguf.wcache.pk"), 30);
        Put(Path.Combine("models", "b.gguf.aclip"), 3);
        Put(Path.Combine("aclip", "b.gguf.0123.aclip"), 4);
        Put(Path.Combine("cache", "b.gguf-01234567.wcache"), 50);
        Put(Path.Combine("cache", "b.gguf-01234567.wcache.pk"), 5);
        Put(Path.Combine("cache", "bb.gguf-01234567.wcache"), 1000);
        var a = Put(Path.Combine("models", "A.gguf"), 10);
        File.WriteAllText(Path.Combine(_home, "config.ini"), $"# path = no\n[pull]\npath = no\n[model]\npath = {b}\n");
        Assert.Equal(new[] { new NpuModel("A", a, 10, false), new NpuModel("b", b, 212, true) }, charsiu.Models());
        Assert.Equal(b, charsiu.Known(b));
        foreach (var other in new[] { Path.Combine(_home, "config.ini"), "b", Path.Combine(_home, "models", "c.gguf") })
            Assert.Equal("model_gone", Assert.Throws<UpdateException>(() => charsiu.Known(other)).Code);
    }

    [Theory]
    [InlineData("[load 110 ms | staging 6885 ms | prompt 23 tok in 295 ms, 78.08 tok/s | gen 64 tok in 2291 ms, 27.93 tok/s | peak 0 MB]", 27.93, true)]
    [InlineData("[load 110 ms | prompt 5 tok in 900 ms, 5.5 tok/s | gen 64 tok in 16000 ms, 4 tok/s | peak 0 MB]", 4, false)]
    public void TheRateIsThatOfTheAnswer(string line, double rate, bool npu)
    {
        Assert.Equal(new NpuSpeed(rate, npu), Charsiu.Speed(["charsiu: something", line, ""]));
        Assert.Null(Charsiu.Speed(["charsiu: out of memory", "prompt 23 tok in 295 ms, 78.08 tok/s"]));
    }

    [Fact]
    public void WhoAnswersAtTheAddress()
    {
        const string charsiu = "charsiu, model Qwen3-0.6B, context 2048\nPOST /v1/chat/completions\n";
        Assert.Equal(new NpuServer(ServerState.Ours, "Qwen3-0.6B"), NpuServer.Of(charsiu, true));
        Assert.Equal(new NpuServer(ServerState.Charsiu, "Qwen3-0.6B"), NpuServer.Of(charsiu, false));
        foreach (var other in new[] { "Ollama is running", "", "charsiu" }) Assert.Equal(ServerState.Other, NpuServer.Of(other, true).State);
    }

    [Fact]
    public async Task TheServiceForOtherPrograms()
    {
        var backend = Backend();
        var page = new NpuViewModel(backend, new Texts(), new Texts(), new Texts());
        await page.LoadAsync();
        // What charsiu takes by itself comes first.
        Assert.Equal((0, "ServerOff", true, false), (page.ServedModel, page.ServerText, page.CanServe, page.IsServing));
        page.ServedModel = 1;
        page.ServedModel = -1;
        await page.LoadAsync();
        Assert.Equal(1, page.ServedModel);
        backend.NpuError = "serve_failed";
        await page.ServeAsync(true);
        Assert.Equal(("Error_serve_failed", false, false), (page.Error, page.IsServing, page.IsTesting));
        backend.NpuError = null;
        await page.ServeAsync(true);
        Assert.Equal(("", true, "ServerOn", true), (page.Error, page.IsServing, page.ServerText, page.CanServe));
        Assert.Equal("npu serve " + page.Models[1].Path, backend.Calls[^1]);
        // Another page object, later: it still runs.
        var later = new NpuViewModel(backend, new Texts(), new Texts(), new Texts());
        await later.LoadAsync();
        Assert.Equal((true, 1), (later.IsServing, later.ServedModel));
        await later.ServeAsync(false);
        Assert.Equal((false, "npu serve off"), (later.IsServing, backend.Calls[^1]));
        foreach (var (state, text) in new[] { (ServerState.Other, "ServerOther"), (ServerState.Charsiu, "ServerCharsiu") })
        {
            backend.Server = new NpuServer(state, null);
            await page.LoadAsync();
            Assert.Equal((text, false, false), (page.ServerText, page.CanServe, page.IsServing));
        }
    }

    private sealed class Texts : IUpdateTexts
    {
        public string Get(string key) => key is "Speed" or "SpeedCpu" ? key + " {0} {1}" : key is "Cores" or "Driver" or "Temperature" or "State_Error" or "InUse" ? key + " {0}" : key;
    }

    private static FakeBackend Backend(bool open = true) => new()
    {
        Control = Control(open ? """{"schema":1,"open":[{"function":"npu-page"}]}""" : """{"schema":1}"""),
    };

    private static RemoteControl Control(string json) => RemoteControl.Parse(System.Text.Encoding.UTF8.GetBytes(json), "0.1.5")!;

    [Fact]
    public async Task ThePageTestsAndRemovesAModel()
    {
        var backend = Backend();
        Assert.True(NpuViewModel.MayShow(backend));
        Assert.False(NpuViewModel.MayShow(Backend(false)));
        Assert.False(NpuViewModel.MayShow(new FakeBackend { Control = backend.Control, HasNpu = false }));
        var page = new NpuViewModel(backend, new Texts(), new Texts(), new Texts());
        await page.LoadAsync();
        Assert.Equal((true, "State_Works", "", "Cores 3 Driver 1.10.16.24 Temperature 51"), (page.Works, page.State, page.Why, page.Details));
        Assert.DoesNotContain("npu find", backend.Calls);
        Assert.Equal((2, "InUse 2.6 GB", "InstallDesktop", true), (page.Models.Count, page.Models[0].Details, page.DesktopText, page.CanConsole));
        var path = page.Models[1].Path;
        await page.TestAsync(path);
        Assert.Equal(("Speed Qwen3-0.6B-Q4_0 27.9", false, false), (page.Result, page.IsSlow, page.IsTesting));
        backend.Speed = new NpuSpeed(4, false);
        await page.TestAsync(path);
        Assert.Equal(("SpeedCpu Qwen3-0.6B-Q4_0 4.0", true), (page.Result, page.IsSlow));
        backend.NpuError = "npu_busy";
        await page.TestAsync(path);
        Assert.Equal(("", "Error_npu_busy", true), (page.Result, page.Error, page.CanStart));
        await page.RemoveAsync(path);
        Assert.Equal(("Error_npu_busy", 2), (page.Error, page.Models.Count));
        backend.NpuError = null;
        await page.RemoveAsync(path);
        Assert.Equal(("", 1), (page.Error, page.Models.Count));
        // One that is not in the list is neither run nor removed.
        var calls = backend.Calls.Count;
        await page.TestAsync(path);
        Assert.Equal(calls, backend.Calls.Count);
    }

    [Fact]
    public async Task CharsiuDesktopIsInstalledHereAndThenOpened()
    {
        var backend = Backend();
        var page = new NpuViewModel(backend, new Texts(), new Texts(), new Texts());
        await page.LoadAsync();
        backend.InstallResult = new UpdateResult([new UpdateOutcome("charsiu", "hash_mismatch", false)], false, false);
        await page.DesktopAsync();
        Assert.Equal(("Error_hash_mismatch", "", false), (page.Error, page.Result, page.HasDesktop));
        backend.InstallResult = null;
        await page.DesktopAsync();
        Assert.Contains("update install charsiu", backend.Calls);
        Assert.Equal(("", "Installed", "OpenDesktop", false), (page.Error, page.Result, page.DesktopText, page.IsTesting));
        await page.DesktopAsync();
        await page.ConsoleAsync();
        Assert.Equal(new[] { "npu desktop", "npu console" }, backend.Calls.TakeLast(2));
        // The control file can close the installation, not the program.
        var closed = new FakeBackend { Control = Control("""{"schema":1,"open":[{"function":"npu-page"}],"closed":[{"function":"update-charsiu","reason":{"en":"x","zh-Hans":"x"}}]}""") };
        page = new NpuViewModel(closed, new Texts(), new Texts(), new Texts());
        await page.LoadAsync();
        Assert.Equal((false, "Error_closed"), (page.CanDesktop, page.DesktopNote));
        closed.Npu = closed.Npu with { HasDesktop = true };
        await page.LoadAsync();
        Assert.Equal((true, "DesktopNote"), (page.CanDesktop, page.DesktopNote));
    }

    // A ComboBox writes the first item back when its list is filled.
    [Fact]
    public async Task TheListDoesNotTakeTheChoiceAway()
    {
        var backend = Backend();
        backend.Npu = backend.Npu with { Models = backend.Npu.Models.Select((m, i) => m with { InUse = i == 1 }).ToList() };
        var page = new NpuViewModel(backend, new Texts(), new Texts(), new Texts());
        page.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(page.ServerModels)) page.ServedModel = 0; };
        await page.LoadAsync();
        Assert.Equal(1, page.ServedModel);
    }

    // Two programs cannot have the NPU: the second one waits for the first.
    [Fact]
    public async Task OpeningAnOlderCharsiuDesktopEndsTheService()
    {
        var backend = Backend();
        backend.Npu = backend.Npu with { HasDesktop = true };
        var page = new NpuViewModel(backend, new Texts(), new Texts(), new Texts());
        await page.LoadAsync();
        await page.ServeAsync(true);
        Assert.True(page.IsServing);
        await page.DesktopAsync();
        Assert.Equal((false, "ServerStopped", "", "npu desktop"), (page.IsServing, page.Result, page.Error, backend.Calls[^1]));
        // Since 0.4.3 it uses the service.
        backend.Npu = backend.Npu with { DesktopShares = true };
        await page.LoadAsync();
        await page.ServeAsync(true);
        await page.DesktopAsync();
        Assert.Equal((true, "", "", "npu desktop"), (page.IsServing, page.Result, page.Error, backend.Calls[^1]));
    }

    [Fact]
    public async Task AStoppedTestSaysNothing()
    {
        var backend = Backend();
        backend.StepDelay = TimeSpan.FromSeconds(30);
        var page = new NpuViewModel(backend, new Texts(), new Texts(), new Texts());
        var load = page.LoadAsync();
        backend.StepDelay = TimeSpan.FromSeconds(30);
        await load;
        var test = page.TestAsync(page.Models[0].Path);
        Assert.Equal((true, false), (page.IsTesting, page.CanStart));
        page.StopTest();
        await test;
        Assert.Equal(("", false, "", false), (page.Result, page.HasError, page.Error, page.IsTesting));
    }

    [Theory]
    [InlineData(DeviceState.NoDriver, "State_NoDriver", "Why_NoDriver")]
    [InlineData(DeviceState.FirmwareOff, "State_FirmwareOff", "Why_FirmwareOff")]
    [InlineData(DeviceState.Error, "State_Error 31", "Why_Error")]
    [InlineData(DeviceState.Reinstalls, "State_Reinstalls", "Why_Restart")]
    [InlineData(null, "NotThere", "Why_NotThere")]
    public async Task AnNpuThatDoesNotRunSaysWhy(DeviceState? state, string says, string why)
    {
        var backend = Backend();
        backend.Npu = backend.Npu with { Device = null };
        backend.NpuFound = state is { } s ? new NpuInfo(s, 31, null, 3) : null;
        var page = new NpuViewModel(backend, new Texts(), new Texts(), new Texts());
        await page.LoadAsync();
        Assert.Equal((says, why, false), (page.State, page.Why, page.Works));
    }
}
