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
        await vm.CollectAsync();
        Assert.Contains("diagnostics", fake.Calls);
        Assert.Equal(fake.LogsPath, vm.DiagnosticsPath);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task AFailureLeavesNoPath()
    {
        var vm = new HelpViewModel(new FakeBackend { FailWith = new BackendError("logs_failed", "no") });
        await vm.CollectAsync();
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

    public void Dispose() => Directory.Delete(_folder, true);
}
