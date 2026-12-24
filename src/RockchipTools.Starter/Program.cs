// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using RockchipTools.Core.Update;

namespace RockchipTools.Starter;

// The RockchipTools.exe in Program Files\Rockchip Tools App. It starts the
// window of the current version. A version that starts for the first time has
// to show its window; if it does not, the one before it starts instead, now
// and from then on. This program does not change with an update.
internal static class Program
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(90);

    private static int Main(string[] args)
    {
        var layout = new AppLayout(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory));
        if (layout.ReadState() is not AppState state) return 2;
        var marks = new StartMarks(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppLayout.FolderName));
        var plan = StartPlan.Make(state, marks, v => File.Exists(Path.Combine(layout.VersionFolder(v), AppLayout.WindowFile)));

        var process = Start(layout, plan.Version, args, plan.Failed);
        if (!plan.Watch) return process is null ? 1 : 0;
        var clock = Stopwatch.StartNew();
        while (process is not null && !process.HasExited && clock.Elapsed < Patience)
        {
            if (marks.Has(StartPlan.Started, state)) return 0;
            Thread.Sleep(250);
        }
        if (marks.Has(StartPlan.Started, state)) return 0;
        try { process?.Kill(true); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        marks.Set(StartPlan.FailedMark, state);
        return Start(layout, plan.Fallback!, args, state.Current) is null ? 1 : 0;
    }

    private static Process? Start(AppLayout layout, string version, string[] args, string? failed)
    {
        var folder = layout.VersionFolder(version);
        var info = new ProcessStartInfo(Path.Combine(folder, AppLayout.WindowFile)) { UseShellExecute = false, WorkingDirectory = folder };
        foreach (var a in args) info.ArgumentList.Add(a);
        if (failed is not null)
        {
            info.ArgumentList.Add("--update-failed");
            info.ArgumentList.Add(failed);
        }
        try { return Process.Start(info); }
        catch (System.ComponentModel.Win32Exception) { return null; }
    }
}
