// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;
using RockchipTools.Core.Devices;
using RockchipTools.Core.Update;

namespace RockchipTools.Core;

// This Windows, as the graphics guard sees it.
[SupportedOSPlatform("windows")]
public sealed class GuardSystem(Machine machine, IDeviceNodes nodes, DeviceChanger changer, IProgramRunner runner, string windowsFolder, Action<string> log) : IGuardSystem
{
    private const string DriverFile = "maliwddm.sys";
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern uint WTSGetActiveConsoleSessionId();

    // A key that is gone with the next start.
    public bool IsFirstRun()
    {
        const string key = @"SOFTWARE\Rockchip Tools\Started";
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using (var there = root.OpenSubKey(key)) { if (there is not null) return false; }
        using var made = root.CreateSubKey(key, RegistryKeyPermissionCheck.Default, RegistryOptions.Volatile);
        return true;
    }

    public LastEnd LastEnd()
    {
        LastEnd Read() => GuardEvents.End(EventLogText.Newest("System", GuardEvents.StartQuery, 20));
        var end = Read();
        // Right after the start the log may not have it yet.
        if (!end.Unclean && Environment.TickCount64 < 120_000)
        {
            Thread.Sleep(5000);
            end = Read();
        }
        return end;
    }

    private DriverDevice? _adapter;

    // The whole list only when something is new: this is asked again and again.
    public DriverDevice? Adapter() => _adapter =
        (_adapter is null ? null : DeviceList.Again(machine, nodes, _adapter) is { IsPresent: true } same ? same : null)
        ?? DeviceList.Read(machine, nodes).FirstOrDefault(d => d.IsGraphics && d.IsPresent);

    public long NewestRecord() => EventLogText.Newest("Application", "*", 1).FirstOrDefault()?.Record ?? 0;

    public IReadOnlyList<DwmEnd> DwmEnds(long since) => EventLogText.Newest("Application", GuardEvents.DwmQuery(since), 200)
        .Where(e => e.Record > since).Select(GuardEvents.Dwm).OfType<DwmEnd>().ToList();

    public int? DwmProcess()
    {
        var session = WTSGetActiveConsoleSessionId();
        int? id = null;
        foreach (var p in Process.GetProcessesByName("dwm"))
        {
            using (p)
            {
                try { if ((uint)p.SessionId == session) id = p.Id; }
                catch (InvalidOperationException) { }
            }
        }
        return id;
    }

    public bool IsSetup() => Setup("OOBEInProgress") == 1 || Setup("SystemSetupInProgress") == 1;

    // 1 below ChildCompletion: a pass of setup runs. A restart in it ends with
    // "The computer restarted unexpectedly", and Windows has to be put on again.
    public bool MayRestart() => Setup("setup.exe", @"\Status\ChildCompletion") != 1 && Setup("oobeldr.exe", @"\Status\ChildCompletion") != 1;

    private uint? Setup(string name, string below = "")
    {
        try { return machine.LocalMachine.ReadDword(@"SYSTEM\Setup" + below, name); }
        catch (IOException) { return null; }
    }

    public bool? DumpNamesGraphics(LastEnd end)
    {
        try
        {
            var folder = new DirectoryInfo(Path.Combine(windowsFolder, "Minidump"));
            if (!folder.Exists) return null;
            foreach (var f in folder.EnumerateFiles("*.dmp").OrderByDescending(f => f.LastWriteTimeUtc).Take(3))
            {
                if (f.Length > 32 << 20 || MiniDump.Read(File.ReadAllBytes(f.FullName)) is not MiniDump d) continue;
                if (d.Code == end.Code && d.FirstParameter == end.FirstParameter) return d.Names(DriverFile);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return null;
    }

    public bool TurnOff(DriverDevice adapter)
    {
        try { return changer.Apply(DeviceChanger.Off, [adapter.Id]) && Adapter() is { IsOff: true }; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log(e.Message);
            return false;
        }
    }

    public void Restart()
    {
        Log("restart");
        var system = Path.Combine(windowsFolder, "System32");
        runner.RunAsync(Path.Combine(system, "shutdown.exe"),
            "/r /t 20 /c \"Rockchip Tools: the graphics driver does not work and was turned off.\"", system, Log, TimeSpan.FromMinutes(1)).Wait();
    }

    public TimeSpan Clock => _clock.Elapsed;
    public DateTimeOffset Now => DateTimeOffset.UtcNow;
    public Task WaitAsync(TimeSpan time) => Task.Delay(time);
    public void Log(string text) => log(text);
}
