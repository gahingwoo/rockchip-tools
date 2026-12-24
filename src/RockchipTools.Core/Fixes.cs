// SPDX-License-Identifier: GPL-2.0-only
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using RockchipTools.Core.Update;

namespace RockchipTools.Core;

// Which one-click fixes make sense on this machine.
public sealed record FixOffer(bool Wifi, bool Ssh, bool Diagnostics);

// The answer of woa-wifi-fix.ps1 (schema 1). Message is finished text for the
// user, in the language the script was asked for.
public sealed record WifiReport(string Status, bool RestartNeeded, IReadOnlyList<string> Found, string Message)
{
    // Broken by itself. A radio or a service somebody switched off is not.
    private static readonly string[] Broken = ["files-missing", "device-error", "driver-missing"];

    // What to tell the user, or null when nothing is broken. A missing driver
    // or missing files explain a device that does not start.
    public string? Problem => Status is "needs-fix" or "files-missing" or "device-error" or "driver-missing"
        ? new[] { "driver-missing", "files-missing", "device-error" }.FirstOrDefault(p => Found.Contains(p) || Status == p)
        : null;

    public bool IsBroken => Problem is not null && Broken.Contains(Problem);

    public bool Worked => Status is "ok" or "fixed";

    public static WifiReport? Parse(string? json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            if (r.GetProperty("schema").GetInt32() != 1) return null;
            // PowerShell writes a list of one as the one.
            var found = r.TryGetProperty("found", out var f)
                ? f.ValueKind == JsonValueKind.Array ? f.EnumerateArray().Select(x => x.GetString() ?? "").ToList()
                    : f.ValueKind == JsonValueKind.String ? [f.GetString()!] : new List<string>()
                : [];
            return new WifiReport(r.GetProperty("status").GetString() ?? "error",
                r.TryGetProperty("restartNeeded", out var n) && n.ValueKind == JsonValueKind.True, found,
                r.TryGetProperty("message", out var m) ? m.GetString() ?? "" : "");
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }
}

// Runs woa-wifi-fix.ps1 of woa-rockchip, which comes with this program.
// folder: where it and install-firmware.ps1 lie.
public sealed class WifiFix(IProgramRunner runner, string folder, string windowsFolder)
{
    public const string Script = "woa-wifi-fix.ps1";

    // It downloads with several tries; without a network that takes a while.
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(12);

    public bool IsThere => File.Exists(Path.Combine(folder, Script));

    public Task<string?> CheckAsync(string language) => RunAsync("-Check ", language);

    public Task<string?> FixAsync(string language) => RunAsync("", language);

    // The JSON object the script printed, or null.
    private async Task<string?> RunAsync(string more, string language)
    {
        if (!IsThere) return null;
        string? json = null;
        await runner.RunAsync(
            Path.Combine(windowsFolder, "System32", "WindowsPowerShell", "v1.0", "powershell.exe"),
            $"-NoProfile -ExecutionPolicy Bypass -File \"{Path.Combine(folder, Script)}\" {more}-Json -Lang {(language == "zh-CN" ? "zh-CN" : "en")}",
            folder, l => { if (l.StartsWith('{')) json = l; }, Limit).ConfigureAwait(false);
        return json;
    }
}
