// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace RockchipTools.Core;

// This Windows, as the watch over a display trial sees it.
[SupportedOSPlatform("windows")]
public sealed class TrialSystem(string windowsFolder, string program, Action<string> log) : ITrialSystem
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

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfo
    {
        public int Size;
        public nint Reserved, Desktop, Title;
        public int X, Y, Width, Height, Columns, Rows, Fill, Flags;
        public short Show, Size2;
        public nint Reserved2, In, Out, Error;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInfo
    {
        public nint Process, Thread;
        public int ProcessId, ThreadId;
    }

    [DllImport("wtsapi32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern bool WTSQueryUserToken(uint session, out nint token);

    [DllImport("userenv.dll", ExactSpelling = true, SetLastError = true)]
    private static extern bool CreateEnvironmentBlock(out nint block, nint token, bool inherit);

    [DllImport("userenv.dll", ExactSpelling = true)]
    private static extern bool DestroyEnvironmentBlock(nint block);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern bool CreateProcessAsUserW(nint token, string file, nint commandLine, nint process, nint thread, bool inherit,
        uint flags, nint environment, string folder, in StartupInfo startup, out ProcessInfo made);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern bool CloseHandle(nint handle);

    // With the rights and the folders of that user, not of the system. When it
    // fails nobody is asked, and the settings go back after a while.
    public void OpenWindow()
    {
        nint token = 0, block = 0, desktop = 0;
        try
        {
            if (!WTSQueryUserToken(WTSGetActiveConsoleSessionId(), out token)) { Failed("WTSQueryUserToken"); return; }
            if (!CreateEnvironmentBlock(out block, token, false)) { Failed("CreateEnvironmentBlock"); return; }
            desktop = Marshal.StringToHGlobalUni(@"winsta0\default");
            var start = new StartupInfo { Size = Marshal.SizeOf<StartupInfo>(), Desktop = desktop };
            const uint unicodeEnvironment = 0x400;
            if (!CreateProcessAsUserW(token, program, 0, 0, 0, false, unicodeEnvironment, block, Path.GetDirectoryName(program)!, start, out var made))
            {
                Failed("CreateProcessAsUser");
                return;
            }
            CloseHandle(made.Thread);
            CloseHandle(made.Process);
            log("display settings: the window is open to ask");
        }
        finally
        {
            if (desktop != 0) Marshal.FreeHGlobal(desktop);
            if (block != 0) DestroyEnvironmentBlock(block);
            if (token != 0) CloseHandle(token);
        }

        void Failed(string what) => log($"display settings: no window, {what} {Marshal.GetLastPInvokeError()}");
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
