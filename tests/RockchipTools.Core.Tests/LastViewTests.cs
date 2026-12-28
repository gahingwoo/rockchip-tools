// SPDX-License-Identifier: GPL-2.0-only
using System.Text.Json;
using RockchipTools.Core.Update;

namespace RockchipTools.Core.Tests;

public sealed class LastViewTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("rktools-last-").FullName;

    [Fact]
    public void KeepsWhatWasShownForThisComputerOnly()
    {
        Assert.Equal(KnownView.Nothing, new LastView(_folder, () => "a").Read());
        var fake = new FakeBackend();
        var last = new LastView(_folder, () => "a");
        last.Write(fake.Overview.Drivers);
        last.Write(fake.Updates);
        last.Write(new SshState(true, true, false, 2222, ["ssh-ed25519 AAAA me"]));
        var known = new LastView(_folder, () => "a").Read();
        Assert.Equal(fake.Overview.Drivers, known.Drivers!);
        Assert.Equal(fake.Updates.Items, known.Updates!.Items);
        Assert.Equal(fake.Updates.CheckedAt, known.Updates.CheckedAt);
        Assert.Equal(new SshState(true, true, false, 2222, null), known.Ssh);
        Assert.Equal(KnownView.Nothing, new LastView(_folder, () => "b").Read());
    }

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("{\"key\":\"a\",\"items\":[{\"id\":\"app\",\"status\":\"Nonsense\"}],\"checked\":null}")]
    public void ADamagedFileIsNone(string text)
    {
        foreach (var f in new[] { "drivers", "updates", "ssh" }) File.WriteAllText(Path.Combine(_folder, $"last-{f}.json"), text);
        Assert.Equal(KnownView.Nothing, new LastView(_folder, () => "a").Read());
    }

    [Fact]
    public void TheTimesAreOneObjectOnALine()
    {
        var file = Path.Combine(_folder, "times.jsonl");
        var log = new StartupLog(file, DateTime.UtcNow.AddSeconds(-1), () => [("cpu_ms", 1.25)]);
        log.Mark("window");
        log.Mark("page_open", "Help");
        log.Save();
        var lines = File.ReadAllLines(file).Select(l => JsonDocument.Parse(l).RootElement).ToList();
        Assert.Equal(["window", "page_open"], lines.Select(l => l.GetProperty("event").GetString()));
        Assert.InRange(lines[0].GetProperty("ms").GetDouble(), 1000, 60000);
        Assert.Equal("Help", lines[1].GetProperty("page").GetString());
        Assert.True(lines[1].TryGetProperty("requests", out _));
    }

    public void Dispose() => Directory.Delete(_folder, true);
}
