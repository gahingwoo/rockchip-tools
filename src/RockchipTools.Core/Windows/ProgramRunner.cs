// SPDX-License-Identifier: GPL-2.0-only
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using RockchipTools.Core.Update;

namespace RockchipTools.Core;

// Runs a program for the elevated helper with an environment of its own: the
// one a user can change (PATH, PSModulePath, profiler and start-up hooks)
// does not reach what runs with administrator rights.
[SupportedOSPlatform("windows")]
public sealed class ProgramRunner(bool ownEnvironment = true) : IProgramRunner
{
    // For what the user did not ask for: the window and its pages go first.
    public bool InBackground { get; init; }

    // Ends the program, and what it started, when the user has had enough.
    public CancellationToken Stop { get; init; }

    private static string Folder(Environment.SpecialFolder f) => Environment.GetFolderPath(f);

    public async Task<int> RunAsync(string file, string arguments, string folder, Action<string> line, TimeSpan limit)
    {
        var windows = Folder(Environment.SpecialFolder.Windows);
        var system = Path.Combine(windows, "System32");
        var info = new ProcessStartInfo(file, arguments)
        {
            WorkingDirectory = folder,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        var temp = Path.Combine(windows, "Temp");
        if (ownEnvironment) info.Environment.Clear();
        foreach (var (name, value) in new Dictionary<string, string>
        {
            ["SystemRoot"] = windows,
            ["windir"] = windows,
            ["SystemDrive"] = Path.GetPathRoot(windows)!.TrimEnd('\\'),
            ["ComSpec"] = Path.Combine(system, "cmd.exe"),
            ["PATH"] = string.Join(';', system, windows, Path.Combine(system, "Wbem"),
                Path.Combine(system, "WindowsPowerShell", "v1.0"),
                Path.Combine(windows, "SysWOW64", "WindowsPowerShell", "v1.0")),
            ["PATHEXT"] = ".COM;.EXE;.BAT;.CMD",
            ["PSModulePath"] = Path.Combine(system, "WindowsPowerShell", "v1.0", "Modules"),
            ["ProgramFiles"] = Folder(Environment.SpecialFolder.ProgramFiles),
            ["ProgramW6432"] = Folder(Environment.SpecialFolder.ProgramFiles),
            ["ProgramFiles(x86)"] = Folder(Environment.SpecialFolder.ProgramFilesX86),
            ["CommonProgramFiles"] = Folder(Environment.SpecialFolder.CommonProgramFiles),
            ["CommonProgramW6432"] = Folder(Environment.SpecialFolder.CommonProgramFiles),
            ["ProgramData"] = Folder(Environment.SpecialFolder.CommonApplicationData),
            ["ALLUSERSPROFILE"] = Folder(Environment.SpecialFolder.CommonApplicationData),
            ["PUBLIC"] = Path.GetDirectoryName(Folder(Environment.SpecialFolder.CommonDocuments)) ?? "",
            ["USERPROFILE"] = temp,
            ["APPDATA"] = temp,
            ["LOCALAPPDATA"] = temp,
            ["TEMP"] = temp,
            ["TMP"] = temp,
            ["OS"] = "Windows_NT",
            ["COMPUTERNAME"] = Environment.MachineName,
            ["NUMBER_OF_PROCESSORS"] = Environment.ProcessorCount.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["PROCESSOR_ARCHITECTURE"] = RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "ARM64" : "AMD64",
        })
        {
            if (ownEnvironment) info.Environment[name] = value;
        }

        using var process = new Process { StartInfo = info };
        var gate = new object();
        void Line(object sender, DataReceivedEventArgs e)
        {
            if (e.Data is string s) lock (gate) line(s);
        }
        process.OutputDataReceived += Line;
        process.ErrorDataReceived += Line;
        try
        {
            Work.Process();
            process.Start();
            try { if (InBackground) process.PriorityClass = ProcessPriorityClass.BelowNormal; }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException) { }
        }
        catch (Win32Exception e)
        {
            line(file + ": " + e.Message);
            return -1;
        }
        process.StandardInput.Close();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(Stop);
        timer.CancelAfter(limit);
        try
        {
            await process.WaitForExitAsync(timer.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            line(Stop.IsCancellationRequested ? "stopped by the user" : "stopped: no end after " + limit);
            try { process.Kill(true); }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException) { }
            return -2;
        }
        return process.ExitCode;
    }
}
