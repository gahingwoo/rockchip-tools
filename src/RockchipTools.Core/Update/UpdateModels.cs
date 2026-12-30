// SPDX-License-Identifier: GPL-2.0-only
namespace RockchipTools.Core.Update;

// What the user chose on the Updates page.
public sealed record UpdateOptions(bool AutoCheck, bool PreReleases, IReadOnlyList<string> Mirrors)
{
    public static readonly UpdateOptions Default = new(true, false, []);
}

// Cached: what is known, no network. IfDue: ask when the last time is a day
// ago and the user did not turn that off. Now: ask.
public enum CheckMode { Cached, IfDue, Now }

public enum UpdateStatus
{
    Unknown, UpToDate, Available, NotInstalled, NoRelease, OnlyPreRelease,
    // The new drivers are in Windows and wait for the restart.
    RestartPending,
    // There is a newer one, and this program cannot install it here.
    Manual,
}

// Note is a code the window has a text for, or null.
public sealed record UpdateItem(
    string Id, UpdateStatus Status, string? Installed, string? Available, int Changes, string? Note, string? Link)
{
    // Set when the installed version was withdrawn.
    public Withdrawn? Withdrawn { get; init; }

    // Available is newer than what is installed. Not so for the first install,
    // and not for a firmware whose version is not known.
    public bool HasNewer => Installed is not null && Installed != Available &&
        (Status == UpdateStatus.Available || (Status == UpdateStatus.Manual && Note != "firmware_other"));
}

// Error is a code. Items are there also when the check failed.
public sealed record UpdateOverview(IReadOnlyList<UpdateItem> Items, DateTimeOffset? CheckedAt, string? Error)
{
    public static readonly UpdateOverview Empty = new([], null, null);
}

public sealed record DriverRow(string Name, string? From, string To);

public sealed record PreviewItem(
    string Id, string? From, string To, long Size, bool RestartWindows, bool RestartApp, IReadOnlyList<DriverRow> Drivers);

public sealed record UpdatePreview(IReadOnlyList<PreviewItem> Items);

// Step: download, rights, send, receive, verify, unpack, check, install, write, undo.
public sealed record UpdateProgress(string Id, string Step, int? Percent, bool CanCancel);

public sealed record UpdateOutcome(string Id, string? Error, bool Undone)
{
    // For Error package_refused: why, in the words of the package. Else for the log.
    public string? Detail { get; init; }

    public string? Reason => Error == "package_refused" && Detail is { Length: > 0 } d && !d.StartsWith("install.cmd:", StringComparison.Ordinal) ? d : null;
}

public sealed record UpdateResult(IReadOnlyList<UpdateOutcome> Items, bool RestartWindows, bool RestartApp);
