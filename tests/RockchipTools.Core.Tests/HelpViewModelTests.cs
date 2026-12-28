// SPDX-License-Identifier: GPL-2.0-only
using System.IO.Compression;
using RockchipTools.Core.ViewModels;

namespace RockchipTools.Core.Tests;

public sealed class HelpViewModelTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("rktools-diag-").FullName;

    [Fact]
    public async Task ShowsWhereTheDiagnosticsAre()
    {
        var fake = new FakeBackend();
        var vm = new HelpViewModel(fake);
        Assert.False(vm.HasDiagnostics);
        await vm.CollectAsync(false);
        Assert.Contains("diagnostics", fake.Calls);
        await vm.CollectAsync(true);
        Assert.Contains("diagnostics full", fake.Calls);
        Assert.Equal(fake.LogsPath, vm.DiagnosticsPath);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task AFailureLeavesNoPath()
    {
        var vm = new HelpViewModel(new FakeBackend { FailWith = new BackendError("logs_failed", "no") });
        await vm.CollectAsync(false);
        Assert.Equal("logs_failed", vm.ErrorCode);
        Assert.False(vm.HasDiagnostics);
    }

    [Fact]
    public void TheZipHasTheReportAndTheEndOfALongLog()
    {
        var shortLog = Path.Combine(_folder, "a.log");
        var longLog = Path.Combine(_folder, "b.log");
        File.WriteAllText(shortLog, "one");
        File.WriteAllText(longLog, new string('x', 9 << 20) + "end");
        var zip = Path.Combine(_folder, "d.zip");
        Diagnostics.Write(zip, "Board: x\n", [(shortLog, "a.log"), (longLog, "b.log"), (Path.Combine(_folder, "none"), "none.log")],
            [(longLog, "whole.evtx")], [("edid/1-ABC1234.bin", new byte[] { 1, 2 })]);
        using var z = ZipFile.OpenRead(zip);
        Assert.Equal(new[] { "a.log", "b.log", "whole.evtx", "edid/1-ABC1234.bin", "report.txt" }, z.Entries.Select(e => e.FullName));
        Assert.Equal(8 << 20, z.GetEntry("b.log")!.Length);
        Assert.Equal((9 << 20) + 3, z.GetEntry("whole.evtx")!.Length);
        using var r = new StreamReader(z.GetEntry("report.txt")!.Open());
        Assert.StartsWith("Board: x\r\n", r.ReadToEnd());
    }

    [Fact]
    public void WithAMaskerEveryTextIsMasked()
    {
        var log = Path.Combine(_folder, "a.log");
        var wide = Path.Combine(_folder, "b.log");
        var longLog = Path.Combine(_folder, "c.log");
        File.WriteAllBytes(log, [.. "BOX one\n"u8, 0xC4, 0xE3, .. " box\n"u8]);     // the second line is not UTF-8
        File.WriteAllText(wide, "box two", System.Text.Encoding.Unicode);
        File.WriteAllText(longLog, new string('x', 9 << 20) + "\nthe end of box");
        var zip = Path.Combine(_folder, "m.zip");
        Diagnostics.Write(zip, "Box\n", [(log, "a.log"), (wide, "b.log"), (longLog, "c.log")], null, [("e.bin", new byte[] { 1 })],
            [("events.txt", "at box")], new Masker(new PersonalNames(["BOX"], [], [], [], [])));
        using var z = ZipFile.OpenRead(zip);
        Assert.Equal(new[] { "a.log", "b.log", "c.log", "e.bin", "events.txt", "report.txt" }, z.Entries.Select(e => e.FullName));
        string Text(string name)
        {
            using var r = new StreamReader(z.GetEntry(name)!.Open());
            return r.ReadToEnd();
        }
        Assert.StartsWith("<computer> one\n", Text("a.log"));
        Assert.EndsWith(" <computer>\n", Text("a.log"));
        Assert.Equal("<computer> two", Text("b.log"));
        Assert.Equal("the end of <computer>", Text("c.log"));
        Assert.Equal("at <computer>", Text("events.txt"));
        Assert.StartsWith("<computer>\r\n", Text("report.txt"));
    }

    public void Dispose() => Directory.Delete(_folder, true);
}
