// SPDX-License-Identifier: GPL-2.0-only
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using RockchipTools.Core.Update;

namespace RockchipTools.Core;

public enum SshChange { On, Off, Fix, PasswordOn, PasswordOff, AddKey, RemoveKey }

// The answer of scripts/ssh.ps1. Keys: null when the asker may not read them.
public sealed record SshState(
    bool Installed, bool On, bool Password, int Port, IReadOnlyList<string>? Keys, string? Error = null, string Detail = "")
{
    public static SshState? Parse(string? json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            if (r.GetProperty("schema").GetInt32() != 1) return null;
            var k = r.GetProperty("keys");
            // PowerShell writes a list of one as the one.
            IReadOnlyList<string>? keys = k.ValueKind switch
            {
                JsonValueKind.Array => k.EnumerateArray().Select(x => x.GetString() ?? "").ToList(),
                JsonValueKind.String => [k.GetString()!],
                _ => null,
            };
            return new SshState(r.GetProperty("installed").GetBoolean(), r.GetProperty("on").GetBoolean(),
                r.GetProperty("password").GetBoolean(), r.GetProperty("port").GetInt32(), keys,
                r.GetProperty("error").GetString(), r.GetProperty("detail").GetString() ?? "");
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }
}

public static class SshKey
{
    private static readonly string[] Types =
    [
        "ssh-ed25519", "ssh-rsa", "ecdsa-sha2-nistp256", "ecdsa-sha2-nistp384", "ecdsa-sha2-nistp521",
        "sk-ssh-ed25519@openssh.com", "sk-ecdsa-sha2-nistp256@openssh.com",
    ];

    // One line of a .pub file, cleaned; null when it is none. Options before
    // the type are not taken, and a private key is not one line.
    public static string? Clean(string? text)
    {
        var line = (text ?? "").Trim();
        if (line.Length is 0 or > 8000 || line.Any(char.IsControl)) return null;
        var part = line.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (part.Length < 2 || !Types.Contains(part[0])) return null;
        byte[] blob;
        try { blob = Convert.FromBase64String(part[1]); }
        catch (FormatException) { return null; }
        // The content begins with the length and the name of the type.
        var type = Encoding.ASCII.GetBytes(part[0]);
        if (blob.Length < 4 + type.Length + 16 || blob[0] != 0 || blob[1] != 0 || (blob[2] << 8 | blob[3]) != type.Length ||
            !blob.AsSpan(4, type.Length).SequenceEqual(type)) return null;
        return string.Join(' ', part);
    }

    // What a list shows: its name, or the end of the key.
    public static string NameOf(string line)
    {
        var part = line.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        return part.Length > 2 ? $"{part[2]} ({part[0]})" : part.Length > 1 ? $"{part[0]} ...{part[1][^Math.Min(12, part[1].Length)..]}" : line;
    }
}

// Runs scripts/ssh.ps1, which lies with the fixes.
public sealed class SshScript(IProgramRunner runner, string folder, string windowsFolder)
{
    public const string Script = "ssh.ps1";

    // Installing the server from Windows Update takes minutes.
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(20);

    public bool IsThere => File.Exists(Path.Combine(folder, Script));

    public Task<string?> StateAsync() => RunAsync("State");

    // Null for a key that is none, so that nothing else gets on the command line.
    public async Task<string?> ChangeAsync(SshChange change, string? key)
    {
        if (change is not (SshChange.AddKey or SshChange.RemoveKey)) return await RunAsync(change.ToString()).ConfigureAwait(false);
        return SshKey.Clean(key) is string line
            ? await RunAsync($"{change} -Key {Convert.ToBase64String(Encoding.UTF8.GetBytes(line))}").ConfigureAwait(false)
            : null;
    }

    private async Task<string?> RunAsync(string what)
    {
        if (!IsThere) return null;
        string? json = null;
        await runner.RunAsync(Programs.PowerShell(windowsFolder),
            $"-NoProfile -ExecutionPolicy Bypass -File \"{Path.Combine(folder, Script)}\" -Do {what}",
            folder, l => { if (l.StartsWith('{')) json = l; }, Limit).ConfigureAwait(false);
        return json;
    }
}

public static class SshAddress
{
    // The IPv4 addresses other computers reach, those with a gateway first.
    public static IReadOnlyList<string> Mine() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
        .Select(n => n.GetIPProperties())
        .OrderByDescending(p => p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork))
        .SelectMany(p => p.UnicastAddresses)
        .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
        .Select(a => a.Address.ToString())
        .Where(a => !a.StartsWith("169.254.", StringComparison.Ordinal))
        .Distinct().ToList();

    public static string Command(string user, string address, int port)
    {
        var to = $"{user}@{address}";
        return "ssh " + (port == 22 ? "" : $"-p {port} ") + (user.Contains(' ') ? $"\"{to}\"" : to);
    }
}
