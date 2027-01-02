// SPDX-License-Identifier: GPL-2.0-only
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using RockchipTools.Core.Update;

namespace RockchipTools.Core.Npu;

// Off: nothing answers. Ours: this program started it. Charsiu: somebody else
// did, in a console. Other: another program has the port, such as Ollama.
public enum ServerState { Off, Ours, Charsiu, Other }

public sealed record NpuServer(ServerState State, string? Model)
{
    public static readonly NpuServer Off = new(ServerState.Off, null);

    // What "GET /" gives: "charsiu, model NAME, context 2048".
    public static NpuServer Of(string answer, bool ours)
    {
        const string start = "charsiu, model ", end = ", context ";
        if (!answer.StartsWith(start, StringComparison.Ordinal)) return new NpuServer(ServerState.Other, null);
        var line = answer.Split('\n')[0];
        var stop = line.LastIndexOf(end, StringComparison.Ordinal);
        return new NpuServer(ours ? ServerState.Ours : ServerState.Charsiu, stop > start.Length ? line[start.Length..stop] : null);
    }
}

// "charsiu serve" for the other programs of this computer, in the background. It
// goes on without this window; its process is noted in the folder of the user.
[SupportedOSPlatform("windows")]
public sealed class CharsiuServer(string userFolder)
{
    public const string Root = "http://127.0.0.1:11434/";
    public const string Address = Root + "v1";

    private static readonly HttpClient s_http = new(new SocketsHttpHandler { UseProxy = false, ConnectTimeout = TimeSpan.FromSeconds(1) }) { Timeout = TimeSpan.FromSeconds(3) };

    private string Note => Path.Combine(userFolder, "serve.txt");
    public string Log => Path.Combine(userFolder, "serve.log");

    public async Task<NpuServer> LookAsync(CancellationToken ct = default)
    {
        using var ours = Running();
        try { return NpuServer.Of(await s_http.GetStringAsync(Root, ct).ConfigureAwait(false), ours is not null); }
        // Something answers, in its own way.
        catch (HttpRequestException e) when (e.StatusCode is not null) { return new NpuServer(ServerState.Other, null); }
        catch (Exception e) when (e is HttpRequestException || (e is OperationCanceledException && !ct.IsCancellationRequested)) { return NpuServer.Off; }
    }

    // The one this program started: the number alone can be that of another
    // program by now, so the time of its start counts too.
    private Process? Running()
    {
        try
        {
            if (!File.Exists(Note) || File.ReadAllText(Note).Split(' ') is not [var id, var time]) return null;
            var p = Process.GetProcessById(int.Parse(id, CultureInfo.InvariantCulture));
            if (!p.HasExited && p.StartTime.ToFileTimeUtc().ToString(CultureInfo.InvariantCulture) == time) return p;
            p.Dispose();
        }
        catch (Exception e) when (e is ArgumentException or FormatException or OverflowException or InvalidOperationException or Win32Exception or IOException or UnauthorizedAccessException) { }
        return null;
    }

    // Until it answers: it reads the model first, and prepares its weights the first time.
    public async Task<NpuServer> StartAsync(string script, string model, CancellationToken ct)
    {
        var system = Environment.GetFolderPath(Environment.SpecialFolder.System);
        var shell = Programs.PowerShell(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        Directory.CreateDirectory(userFolder);
        var info = new ProcessStartInfo(Path.Combine(system, "cmd.exe"), $"/d /s /c \"\"{shell}\" {Charsiu.Arguments(script, "serve")} > \"{Log}\" 2>&1\"")
        {
            // Not the folder of charsiu: an update replaces it while the service is on.
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = userFolder,
        };
        // Not among the words: a name can have any character.
        info.Environment["CHARSIU_MODEL"] = model;
        using var p = Process.Start(info) ?? throw new UpdateException("serve_failed");
        File.WriteAllText(Note, $"{p.Id} {p.StartTime.ToFileTimeUtc().ToString(CultureInfo.InvariantCulture)}");
        for (var began = Stopwatch.StartNew(); began.Elapsed < TimeSpan.FromMinutes(10);)
        {
            if (ct.IsCancellationRequested)
            {
                Stop();
                return NpuServer.Off;
            }
            if (p.HasExited) throw new UpdateException("serve_failed", Last());
            if (await LookAsync(CancellationToken.None).ConfigureAwait(false) is { State: ServerState.Ours } s) return s;
            await Task.Delay(1000, CancellationToken.None).ConfigureAwait(false);
        }
        Stop();
        throw new UpdateException("serve_failed", Last());
    }

    public void Stop()
    {
        using var p = Running();
        try
        {
            p?.Kill(true);
            p?.WaitForExit(5000);
            File.Delete(Note);
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException or AggregateException) { }
    }

    private string Last()
    {
        try { return string.Join(" | ", File.ReadLines(Log).TakeLast(5)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ""; }
    }
}
