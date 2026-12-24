// SPDX-License-Identifier: GPL-2.0-only
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using RockchipTools.Core;

namespace RockchipTools.Helper;

// Elevated helper. It accepts only the fixed commands in HelperCommands and
// hands them to the rktool.exe that sits next to this file. The tool path
// never comes from the arguments, the environment or PATH.
internal static class Program
{
    private const string ToolFileName = "rktool.exe";

    private static int Main(string[] args)
    {
        if (!HelperCommands.TryParse(args, out HelperCommand cmd, out string error))
        {
            WriteError("bad_arguments", error);
            return 2;
        }

        // Run only from Program Files, where a normal user cannot replace
        // rktool.exe or the libraries it loads.
        string baseDir = Path.GetFullPath(AppContext.BaseDirectory);
        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (string.IsNullOrEmpty(programFiles) ||
            !baseDir.StartsWith(programFiles.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
        {
            WriteError("bad_location", "the helper runs only from Program Files");
            return 1;
        }

        string tool = Path.Combine(baseDir, ToolFileName);
        if (!File.Exists(tool))
        {
            WriteError("tool_missing", ToolFileName + " was not found next to the helper");
            return 1;
        }

        var info = new ProcessStartInfo
        {
            FileName = tool,
            WorkingDirectory = AppContext.BaseDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            StandardOutputEncoding = new UTF8Encoding(false),
        };
        foreach (string argument in cmd.Arguments)
        {
            info.ArgumentList.Add(argument);
        }

        try
        {
            using Process? process = Process.Start(info);
            if (process is null)
            {
                WriteError("tool_failed", ToolFileName + " did not start");
                return 1;
            }

            // Pass the tool's stdout through unchanged, byte for byte.
            using (Stream output = Console.OpenStandardOutput())
            {
                process.StandardOutput.BaseStream.CopyTo(output);
                output.Flush();
            }

            process.WaitForExit();
            return process.ExitCode;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            WriteError("tool_failed", ex.Message);
            return 1;
        }
    }

    private static void WriteError(string code, string message)
    {
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteNumber("schema", 1);
            json.WriteBoolean("ok", false);
            json.WriteStartObject("error");
            json.WriteString("code", code);
            json.WriteString("message", message);
            json.WriteEndObject();
            json.WriteEndObject();
        }

        // Raw UTF-8 bytes, so the console code page does not matter.
        buffer.WriteByte((byte)'\n');
        using Stream output = Console.OpenStandardOutput();
        output.Write(buffer.ToArray());
        output.Flush();
    }
}
