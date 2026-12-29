// SPDX-License-Identifier: GPL-2.0-only
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RockchipTools.Core.Update;

// app.json: the version to start, and the one before it. Id changes with
// every install, so that a version installed again is watched again.
public sealed record AppState(string Current, string? Previous, string Id);

// How the program lies in Program Files, where only administrators write:
//   RockchipTools.exe     the starter, a small native program
//   app.json              AppState
//   versions\<version>\   the window, the helper and what comes with them
//   packages\, work\, logs\, state\   the helper's own
// The monitor and the NPU tools lie there too (tools\setup\app-setup.ps1 puts
// them there), under the paths other programs know: rk-monitor.exe, npu\, setup\.
public sealed class AppLayout(string root)
{
    public const string FolderName = "Rockchip Tools";
    public const string WindowFile = "RockchipTools.exe";
    public const string HelperFile = "rktool-helper.exe";

    // In the folder of a version.
    public static readonly string SetupScript = Path.Combine("tools", "setup", "app-setup.ps1");

    public string Root { get; } = root;
    public string Versions => Path.Combine(Root, "versions");
    public string Packages => Path.Combine(Root, "packages");
    public string Work => Path.Combine(Root, "work");
    public string Logs => Path.Combine(Root, "logs");
    // What the helper and the graphics guard know (docs/drivers.md).
    public string State => Path.Combine(Root, "state");
    public string StateFile => Path.Combine(Root, "app.json");
    public string Starter => Path.Combine(Root, WindowFile);
    public string VersionFolder(string version) => Path.Combine(Versions, version);

    // The layout a program in versions\<version> belongs to, or null.
    public static AppLayout? Of(string programFolder, string programFiles)
    {
        var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(programFolder));
        var versions = Path.GetDirectoryName(folder);
        var root = Path.GetDirectoryName(versions);
        if (root is null || programFiles.Length == 0) return null;
        var expected = Path.Combine(Path.GetFullPath(programFiles), FolderName);
        return string.Equals(root, expected, StringComparison.OrdinalIgnoreCase) &&
               string.Equals(Path.GetFileName(versions), "versions", StringComparison.OrdinalIgnoreCase)
            ? new AppLayout(root)
            : null;
    }

    public AppState? ReadState()
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(StateFile));
            var r = doc.RootElement;
            var current = r.GetProperty("current").GetString();
            var previous = r.TryGetProperty("previous", out var p) ? p.GetString() : null;
            var id = r.TryGetProperty("id", out var i) ? i.GetString() : null;
            if (!IsVersion(current) || (previous is not null && !IsVersion(previous))) return null;
            return new AppState(current!, previous, IsVersion(id) ? id! : "0");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException
            or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    public void WriteState(AppState state)
    {
        var o = new JsonObject { ["current"] = state.Current, ["previous"] = state.Previous, ["id"] = state.Id };
        var next = StateFile + ".new";
        File.WriteAllText(next, o.ToJsonString());
        File.Move(next, StateFile, true);
    }

    // A folder name and nothing else.
    private static bool IsVersion(string? s) =>
        s is { Length: > 0 and <= 80 } && s[0] != '.' && s.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-');
}

// Which version to start. Marks are small files of the user: "started" says
// that a version once showed its window, "failed" that it did not. They only
// choose between two versions an administrator installed.
public sealed class StartMarks(string userFolder)
{
    private string FileOf(string kind, AppState s) => Path.Combine(userFolder, "start", $"{kind}-{s.Current}-{s.Id}");

    public bool Has(string kind, AppState state) => File.Exists(FileOf(kind, state));

    public void Set(string kind, AppState state)
    {
        try
        {
            Directory.CreateDirectory(Path.Combine(userFolder, "start"));
            File.WriteAllText(FileOf(kind, state), "");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

// Watch: wait until the window says it has started; Fallback: start this one
// when it does not. Failed: the newer version that did not start.
public sealed record StartPlan(string Version, bool Watch, string? Fallback, string? Failed)
{
    public const string Started = "started";
    public const string FailedMark = "failed";

    public static StartPlan Make(AppState state, StartMarks marks, Func<string, bool> exists)
    {
        var back = state.Previous is string p && p != state.Current && exists(p) ? p : null;
        if (back is not null && (!exists(state.Current) || marks.Has(FailedMark, state)))
            return new StartPlan(back, false, null, state.Current);
        var known = marks.Has(Started, state);
        return new StartPlan(state.Current, !known && back is not null, known ? null : back, null);
    }
}
