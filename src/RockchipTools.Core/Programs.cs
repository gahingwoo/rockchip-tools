// SPDX-License-Identifier: GPL-2.0-only
namespace RockchipTools.Core;

// Programs of Windows, by their full path.
public static class Programs
{
    // Windows 10 on ARM may have the 32 bit one only; our scripts know both.
    public static string PowerShell(string windowsFolder)
    {
        string Below(string system) => Path.Combine(windowsFolder, system, "WindowsPowerShell", "v1.0", "powershell.exe");
        return !File.Exists(Below("System32")) && File.Exists(Below("SysWOW64")) ? Below("SysWOW64") : Below("System32");
    }
}
