// SPDX-License-Identifier: GPL-2.0-only
using System.IO.Pipes;
using System.Reflection;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text;
using RockchipTools.Core;
using RockchipTools.Core.Devices;
using RockchipTools.Core.Update;

namespace RockchipTools.Helper;

// The elevated helper: the only program here that changes the system. It
// takes the fixed commands in HelperCommands, no path and no script text.
// Two of them are for tasks that run as SYSTEM.
// It is a native program, so no setting of the user makes it load a library.
[SupportedOSPlatform("windows")]
internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (!HelperCommands.TryParse(args, out HelperCommand cmd, out string error))
            return Say(Envelope.Error(ErrorCodes.Usage, error));

        // Only from its place in Program Files, where a normal user cannot
        // replace it or what it starts.
        AppLayout? layout = AppLayout.Of(AppContext.BaseDirectory, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
        if (layout is null)
            return Say(Envelope.Error("bad_location", "the helper runs only from Program Files"));

        return cmd.Name switch
        {
            HelperCommands.DevicesApply => ApplyDevices(layout),
            HelperCommands.GraphicsGuard => await GuardAsync(layout),
            HelperCommands.SettingsTrial => await TrialAsync(layout),
            _ => await UpdateAsync(layout, cmd.Arguments[3]),
        };
    }

    // The window asks for a board of others only where that is open.
    private static Machine ReadMachine() => WindowsBackend.ReadMachine(AppVersion(), () => true);

    private static string Windows => Environment.GetFolderPath(Environment.SpecialFolder.Windows);

    private static DeviceChanger Changer(AppLayout layout, Machine machine, IProgramRunner runner, Action<string> log) =>
        new(machine, new DeviceNodes(), layout, runner, Windows, Path.Combine(AppContext.BaseDirectory, AppLayout.HelperFile), new GuardStore(layout), log);

    // The second half of DeviceChanger.ChangeAsync, in a task.
    private static int ApplyDevices(AppLayout layout)
    {
        if (!IsSystem()) return Say(Envelope.Error(ErrorCodes.NeedsElevation, "for a task of the system only"));
        var machine = ReadMachine();
        return Changer(layout, machine, new ProgramRunner(), new UpdateInstaller(machine, layout, new ProgramRunner(), Windows).Log).Apply() ? 0 : 1;
    }

    private static HardwareChanger Hardware(AppLayout layout, Machine machine, IProgramRunner runner, Action<string> log)
    {
        var trial = new DisplayTrial(layout);
        return new(new HardwareSettings(machine, trial), trial, runner, Windows, Path.Combine(AppContext.BaseDirectory, AppLayout.HelperFile), log);
    }

    // The task at the start of Windows after display settings were changed.
    private static async Task<int> TrialAsync(AppLayout layout)
    {
        if (!IsSystem()) return Say(Envelope.Error(ErrorCodes.NeedsElevation, "for a task of the system only"));
        using var one = new Mutex(false, @"Global\RockchipToolsDisplayTrial");
        try
        {
            if (!one.WaitOne(0)) return 0;
        }
        catch (AbandonedMutexException) { }
        var machine = ReadMachine();
        var log = new UpdateInstaller(machine, layout, new ProgramRunner(), Windows).Log;
        try
        {
            await new DisplayTrialWatch(new TrialSystem(Windows, layout.Starter, log), new DisplayTrial(layout), new HardwareSettings(machine)).RunAsync();
            if (new DisplayTrial(layout).Read() is null) await Hardware(layout, machine, new ProgramRunner(), log).RemoveTaskAsync();
            return 0;
        }
        catch (Exception e)
        {
            log("display trial: " + e);
            return 1;
        }
    }

    // The task "Graphics guard": at the start of Windows and when dwm.exe ended.
    private static async Task<int> GuardAsync(AppLayout layout)
    {
        if (!IsSystem()) return Say(Envelope.Error(ErrorCodes.NeedsElevation, "for a task of the system only"));
        using var one = new Mutex(false, @"Global\RockchipToolsGuard");
        try
        {
            if (!one.WaitOne(0)) return 0;
        }
        catch (AbandonedMutexException) { }
        var log = new GuardLog(Path.Combine(layout.Logs, "graphics-guard.log"));
        try
        {
            var machine = ReadMachine();
            using var http = new UpdateHttp(UpdateHttp.NewMachineTrustHandler());
            // Its own copy of the control file: nobody is signed in yet.
            var control = new RemoteControlSource(http, new UpdateStore(layout.State), AppVersion(), () => LocalFeatures.Read(machine.LocalMachine), () => machine.KnownAs);
            var runner = new ProgramRunner();
            var system = new GuardSystem(machine, new DeviceNodes(), Changer(layout, machine, runner, log.Write), runner, Windows, log.Write);
            var guard = new GraphicsGuard(system, new GuardStore(layout));
            var began = Environment.TickCount64;
            if (control.Current.IsOpen(RemoteControl.GraphicsGuard)) await guard.RunAsync();
            else guard.Closed();
            // Once in a start, when the network had time to come up.
            var asked = Path.Combine(layout.State, "control-asked.txt");
            if (File.Exists(asked) && DateTime.UtcNow - File.GetLastWriteTimeUtc(asked) is { TotalHours: >= 0 and < 20 }) return 0;
            await Task.Delay(TimeSpan.FromMilliseconds(Math.Max(0, 90_000 - (Environment.TickCount64 - began))));
            using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(1));
            if (await control.RefreshAsync(limit.Token)) log.Write($"the control file changed, open: {control.Current.IsOpen(RemoteControl.GraphicsGuard)}");
            Directory.CreateDirectory(layout.State);
            File.WriteAllText(asked, "");
            return 0;
        }
        catch (Exception e)
        {
            log.Write(e.ToString());
            return 1;
        }
    }

    private sealed class GuardLog(string file)
    {
        public void Write(string text)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                if (File.Exists(file) && new FileInfo(file).Length > 1 << 20) File.Move(file, file + ".old", true);
                using var f = new FileStream(file, FileMode.Append);
                f.Write(Encoding.UTF8.GetBytes($"{DateTime.Now:s} {text}{Environment.NewLine}"));
                f.Flush(true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    // The id is the name of the pipe the window waits at.
    private static async Task<int> UpdateAsync(AppLayout layout, string pipeName)
    {
        if (!IsElevated()) return Say(Envelope.Error(ErrorCodes.NeedsElevation, "Administrator rights are required."));
        using var one = new Mutex(false, @"Global\RockchipToolsUpdate");
        try
        {
            if (!one.WaitOne(0)) return Say(Envelope.Error("busy", "another update runs"));
        }
        catch (AbandonedMutexException) { }

        // The window may see who the helper is, and may not act as it.
        var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous,
            TokenImpersonationLevel.Identification);
        try { await pipe.ConnectAsync(10000); }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException)
        {
            return Say(Envelope.Error("no_window", e.Message));
        }

        using var http = new UpdateHttp(UpdateHttp.NewMachineTrustHandler());
        var machine = ReadMachine();
        var runner = new ProgramRunner();
        var installer = new UpdateInstaller(machine, layout, runner, Windows) { IsAdmins = FileOwner.IsAdmins };
        var server = new HelperServer(pipe, installer, new CatalogLoader(http, []), TrustedKeys.Manifest,
            new WifiFix(runner, Path.Combine(AppContext.BaseDirectory, "fixes"), Windows),
            new SshScript(runner, Path.Combine(AppContext.BaseDirectory, "fixes"), Windows),
            Changer(layout, machine, runner, installer.Log), Hardware(layout, machine, runner, installer.Log));
        await server.RunAsync();
        return 0;
    }

    private static string AppVersion() =>
        typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";

    private static bool IsElevated()
    {
        using WindowsIdentity id = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
    }

    private static bool IsSystem()
    {
        using WindowsIdentity id = WindowsIdentity.GetCurrent();
        return id.IsSystem;
    }

    // Raw UTF-8 bytes, so the console code page does not matter.
    private static int Say(CommandResult r)
    {
        using Stream output = Console.OpenStandardOutput();
        output.Write(Encoding.UTF8.GetBytes(r.Line + "\n"));
        output.Flush();
        return r.ExitCode;
    }
}
