// SPDX-License-Identifier: GPL-2.0-only
using System.Reflection;

namespace RockchipTools.App;

// The version of this build, for example "0.1.0-ci.45 (1a2b3c4)".
internal static class AppVersion
{
    private static readonly string Full = typeof(AppVersion).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";

    // Without the commit: "0.1.0-ci.45".
    public static string Number { get; } = Full.Split('+')[0];

    public static string Text { get; } = Read(Full);

    private static string Read(string full)
    {
        int plus = full.IndexOf('+');
        if (plus < 0) return full;
        string commit = full[(plus + 1)..];
        return full[..plus] + " (" + (commit.Length > 7 ? commit[..7] : commit) + ")";
    }
}
