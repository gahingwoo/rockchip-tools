// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace RockchipTools.Core;

// This Windows, as the watch over a display trial sees it.
[SupportedOSPlatform("windows")]
public sealed class TrialSystem(string windowsFolder, Action<string> log) : ITrialSystem
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly WindowsRegistry _users = new(RegistryHive.Users);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern uint WTSGetActiveConsoleSessionId();

    public uint Answer(uint trial) => TrialAnswer.Of(_users, trial);

    // The desktop of the screen, not somebody over SSH.
    public bool IsSignedIn()
    {
        var session = WTSGetActiveConsoleSessionId();
        foreach (var p in Process.GetProcessesByName("explorer"))
        {
            using (p)
            {
                try { if ((uint)p.SessionId == session) return true; }
                catch (InvalidOperationException) { }
            }
        }
        return false;
    }

    public TimeSpan Clock => _clock.Elapsed;
    public Task WaitAsync(TimeSpan time) => Task.Delay(time);
    public void Log(string text) => log(text);

    public void Restart()
    {
        using var p = Process.Start(new ProcessStartInfo(Path.Combine(windowsFolder, "System32", "shutdown.exe"), "/r /t 0 /d p:2:4")
            { UseShellExecute = false, CreateNoWindow = true });
    }
}
