// SPDX-License-Identifier: GPL-2.0-only
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;

namespace RockchipTools.Core;

// The lines of an sshd_config, read as scripts/ssh.ps1 does it.
public static class SshConfig
{
    // The first line of that name before the first Match block, else other.
    public static string Setting(IEnumerable<string> lines, string name, string other)
    {
        foreach (var line in lines)
        {
            var words = line.Split((char[]?)null, 3, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length < 2) continue;
            if (words[0].Equals("Match", StringComparison.OrdinalIgnoreCase)) break;
            if (words[0].Equals(name, StringComparison.OrdinalIgnoreCase)) return words[1];
        }
        return other;
    }

    public static IReadOnlyList<string> Keys(IEnumerable<string> lines) =>
        lines.Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '#').ToList();
}

// "ssh.ps1 -Do State" without PowerShell, which takes seconds to start on a
// board. Everything that changes something stays with the script.
[SupportedOSPlatform("windows")]
public static class SshReader
{
    private const uint Connect = 1, QueryStatus = 4, Running = 4;
    private const int NoSuchService = 1060;

    [StructLayout(LayoutKind.Sequential)]
    private struct Status { public uint Type, State, Accepted, ExitCode, SpecificCode, CheckPoint, WaitHint; }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern nint OpenSCManagerW(string? machine, string? database, uint access);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern nint OpenServiceW(nint manager, string name, uint access);
    [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern int QueryServiceStatus(nint service, out Status status);
    [DllImport("advapi32.dll", ExactSpelling = true)]
    private static extern int CloseServiceHandle(nint handle);

    // Null when it cannot be told this way; then the script is asked.
    public static SshState? Read()
    {
        if (Service("sshd") is not (bool installed, bool on)) return null;
        var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "ssh");
        var config = Lines(Path.Combine(data, "sshd_config"));
        if (!int.TryParse(SshConfig.Setting(config, "Port", "22"), out var port)) return null;
        using var me = WindowsIdentity.GetCurrent();
        var keys = new WindowsPrincipal(me).IsInRole(WindowsBuiltInRole.Administrator)
            ? SshConfig.Keys(Lines(Path.Combine(data, "administrators_authorized_keys"))) : null;
        var password = !SshConfig.Setting(config, "PasswordAuthentication", "yes").Equals("no", StringComparison.OrdinalIgnoreCase);
        return new SshState(installed, on, password, port, keys);
    }

    private static (bool Installed, bool On)? Service(string name)
    {
        var manager = OpenSCManagerW(null, null, Connect);
        if (manager == 0) return null;
        try
        {
            var service = OpenServiceW(manager, name, QueryStatus);
            if (service == 0) return Marshal.GetLastPInvokeError() == NoSuchService ? (false, false) : null;
            try { return QueryServiceStatus(service, out var s) != 0 ? (true, s.State == Running) : null; }
            finally { CloseServiceHandle(service); }
        }
        finally { CloseServiceHandle(manager); }
    }

    private static string[] Lines(string file)
    {
        try { return File.ReadAllLines(file); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }
}
