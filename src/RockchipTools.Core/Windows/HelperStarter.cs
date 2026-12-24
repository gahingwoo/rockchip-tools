// SPDX-License-Identifier: GPL-2.0-only
using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.Versioning;
using RockchipTools.Core.Update;

namespace RockchipTools.Core;

// Asks Windows to start rktool-helper.exe with administrator rights and
// waits for it on a pipe with a random name.
[SupportedOSPlatform("windows")]
public sealed class HelperStarter(AppLayout? layout, string programFolder) : IHelperStarter
{
    private const int RefusedByUser = 1223;

    private string Helper => Path.Combine(programFolder, AppLayout.HelperFile);

    public bool IsAvailable => layout is not null && File.Exists(Helper);

    public async Task<Stream> StartAsync(CancellationToken ct)
    {
        if (!IsAvailable) throw new UpdateException("needs_setup");
        var name = "rktools_" + Guid.NewGuid().ToString("N");
        // The default access of a pipe: its user, administrators, the system.
        var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        try
        {
            using var process = Process.Start(new ProcessStartInfo(Helper, "update install --id " + name)
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = programFolder,
            }) ?? throw new UpdateException("helper_gone");
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromSeconds(60));
            var connected = pipe.WaitForConnectionAsync(limit.Token);
            var ended = process.WaitForExitAsync(limit.Token);
            if (await Task.WhenAny(connected, ended).ConfigureAwait(false) == ended && !pipe.IsConnected)
                throw new UpdateException("helper_gone", "exit " + (process.HasExited ? process.ExitCode : -1));
            await connected.ConfigureAwait(false);
            return pipe;
        }
        catch (Exception e)
        {
            await pipe.DisposeAsync().ConfigureAwait(false);
            throw e switch
            {
                Win32Exception { NativeErrorCode: RefusedByUser } => new UpdateException("rights_refused"),
                Win32Exception w => new UpdateException("helper_gone", w.Message),
                OperationCanceledException when !ct.IsCancellationRequested => new UpdateException("helper_gone", "no answer"),
                _ => e,
            };
        }
    }
}

[SupportedOSPlatform("windows")]
public sealed class UserInstaller : IUserInstaller
{
    public async Task<int> RunAsync(string file, string arguments, CancellationToken ct)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(file, arguments) { UseShellExecute = false });
            if (process is null) return -1;
            await process.WaitForExitAsync(ct).ConfigureAwait(false);
            return process.ExitCode;
        }
        catch (Win32Exception)
        {
            return -1;
        }
    }
}
