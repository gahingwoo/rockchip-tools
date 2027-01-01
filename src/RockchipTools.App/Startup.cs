// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using RockchipTools.Core;

namespace RockchipTools.App;

// The order of the start, and its times.
// --startup-times FILE: writes when the window and each page were there, and
// what that took (docs/interface.md). --tour: opens every page twice and ends.
internal static class Startup
{
    private static readonly StartupLog? s_log = Make();
    private static readonly bool s_tour = s_log is not null && Environment.GetCommandLineArgs().Contains("--tour");
    private static TaskCompletionSource<string>? s_ready;
    private static string s_page = "";
    private static readonly TaskCompletionSource s_quiet = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // The first page has all its values, or takes very long: now is the time
    // for what nobody waits for.
    public static Task Quiet => s_quiet.Task;

    // The next picture of the window, or a second when there is none.
    public static Task NextFrameAsync()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        OnNextFrame(() => done.TrySetResult());
        _ = Task.Delay(TimeSpan.FromSeconds(20)).ContinueWith(_ => s_quiet.TrySetResult(), TaskScheduler.Default);
        return Task.WhenAny(done.Task, Task.Delay(TimeSpan.FromSeconds(1)));
    }

    private static void OnNextFrame(Action then)
    {
        void Rendered(object? sender, RenderedEventArgs e)
        {
            CompositionTarget.Rendered -= Rendered;
            CompositionTarget.Rendering -= Rendering;
            then();
        }
        // Without it there may be no picture until something moves.
        void Rendering(object? sender, object e) { }
        CompositionTarget.Rendered += Rendered;
        CompositionTarget.Rendering += Rendering;
    }

    private static StartupLog? Make()
    {
        if (App.Option("--startup-times") is not string file) return null;
        using var me = Process.GetCurrentProcess();
        return new StartupLog(Path.GetFullPath(file), me.StartTime.ToUniversalTime(), Numbers);
    }

    public static void Mark(string what) => s_log?.Mark(what);

    // After the next picture of the window.
    public static void MarkFrame(string what, string? page = null)
    {
        if (s_log is null) return;
        OnNextFrame(() => s_log.Mark(what, page));
    }

    // The three times of a page: opened by the user, its frame is on the
    // screen, everything in it is of now. Values: something is there to read.
    public static void PageOpen(string page)
    {
        s_page = page;
        s_log?.Mark("page_open", page);
    }

    public static void PageMade(FrameworkElement page)
    {
        if (s_log is null) return;
        var name = s_page;
        void Loaded(object sender, RoutedEventArgs e)
        {
            page.Loaded -= Loaded;
            MarkFrame("page_shown", name);
        }
        page.Loaded += Loaded;
    }

    public static void PageValues(string page) => MarkFrame("page_values", page);

    public static void PageReady(string page)
    {
        s_quiet.TrySetResult();
        if (s_log is null) return;
        s_log.Mark("page_ready", page);
        _ = Task.Run(s_log.Save);
        if (page == s_page) s_ready?.TrySetResult(page);
    }

    // open: selects a page as a click does; false when it is not there any more,
    // such as the Hardware page on a computer without a setting for it.
    public static async Task TourAsync(IReadOnlyList<string> pages, Func<string, bool> open, Action end)
    {
        if (!s_tour) return;
        s_ready = new TaskCompletionSource<string>();
        await Task.WhenAny(s_ready.Task, Task.Delay(TimeSpan.FromSeconds(90)));
        // The first one is open already.
        foreach (var page in pages.Concat(pages).SkipWhile(p => p == s_page))
        {
            await Task.Delay(700);
            s_ready = new TaskCompletionSource<string>();
            if (!open(page)) continue;
            await Task.WhenAny(s_ready.Task, Task.Delay(TimeSpan.FromSeconds(60)));
        }
        await Task.Delay(700);
        s_log!.Mark("end");
        s_log.Save();
        end();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters { public ulong Reads, Writes, Others, ReadBytes, WriteBytes, OtherBytes; }

    [DllImport("kernel32.dll")]
    private static extern int GetProcessIoCounters(nint process, out IoCounters counters);

    [DllImport("kernel32.dll")]
    private static extern nint GetCurrentProcess();

    private static IEnumerable<(string, double)> Numbers()
    {
        GetProcessIoCounters(GetCurrentProcess(), out var io);
        return
        [
            ("cpu_ms", Environment.CpuUsage.TotalTime.TotalMilliseconds),
            // All of the process, also what the libraries of Windows read.
            ("io_reads", io.Reads), ("io_read_bytes", io.ReadBytes),
            ("assemblies", AppDomain.CurrentDomain.GetAssemblies().Length),
            ("jit_methods", JitInfo.GetCompiledMethodCount()),
            ("jit_ms", JitInfo.GetCompilationTime().TotalMilliseconds),
        ];
    }
}
