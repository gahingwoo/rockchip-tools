// SPDX-License-Identifier: GPL-2.0-only
using System.Reflection;

namespace RockchipTools.App;

// The version of this build, for example "0.1.0-ci.45 (1a2b3c4)".
internal static class AppVersion
{
    public static string Text { get; } = Read();

    private static string Read()
    {
        string full = typeof(AppVersion).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
        int plus = full.IndexOf('+');
        if (plus < 0) return full;
        string commit = full[(plus + 1)..];
        return full[..plus] + " (" + (commit.Length > 7 ? commit[..7] : commit) + ")";
    }
}
