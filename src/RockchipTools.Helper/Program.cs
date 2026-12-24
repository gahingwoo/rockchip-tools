// SPDX-License-Identifier: GPL-2.0-only
using System.IO.Pipes;
using System.Reflection;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text;
using RockchipTools.Core;
using RockchipTools.Core.Update;

namespace RockchipTools.Helper;

// The elevated helper: the only program here that changes the system. It
// takes the fixed commands in HelperCommands, no path and no script text.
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

        switch (cmd.Name)
        {
            case HelperCommands.SettingsSet:
                return Say(SetSetting(cmd.Arguments[3], cmd.Arguments[5]));
            case HelperCommands.UpdateInstall:
                return await UpdateAsync(layout, cmd.Arguments[3]);
            default:
                return Say(Envelope.Error("not_available", cmd.Name + " is not connected yet"));
        }
    }

    private static CommandResult SetSetting(string id, string value) => Commands.RunHelper(["set", id, value], () =>
    {
        IRegistry reg = new WindowsRegistry();
        ISystemInfo info = new RegistrySystemInfo(reg);
        return new Backend(new SettingsService(SettingsFile.LoadEmbedded(), reg, new RegistryDeviceLocator(reg), info), info);
    }, IsElevated());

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
        var machine = WindowsBackend.ReadMachine(AppVersion());
        var runner = new ProgramRunner();
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var installer = new UpdateInstaller(machine, layout, runner, windows);
        var server = new HelperServer(pipe, installer, new CatalogLoader(http, []), TrustedKeys.Manifest,
            new WifiFix(runner, Path.Combine(AppContext.BaseDirectory, "fixes"), windows));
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

    // Raw UTF-8 bytes, so the console code page does not matter.
    private static int Say(CommandResult r)
    {
        using Stream output = Console.OpenStandardOutput();
        output.Write(Encoding.UTF8.GetBytes(r.Line + "\n"));
        output.Flush();
        return r.ExitCode;
    }
}
