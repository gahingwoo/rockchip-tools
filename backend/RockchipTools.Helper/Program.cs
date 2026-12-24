// SPDX-License-Identifier: GPL-2.0-only
using System.Runtime.Versioning;
using System.Security.Principal;
using RockchipTools.Core;
using RockchipTools.Platform;

namespace RockchipTools.Helper;

/// <summary>
/// The only program that writes. It accepts a setting id and a value, both
/// checked against the embedded settings.json; never a path or script text.
/// </summary>
public static class Program
{
    public static int Main(string[] args)
    {
        Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        CommandResult r;
        if (OperatingSystem.IsWindows())
        {
            r = Commands.RunHelper(args, () =>
            {
                IRegistry reg = new WindowsRegistry();
                ISystemInfo info = new RegistrySystemInfo(reg);
                var settings = new SettingsService(
                    SettingsFile.LoadEmbedded(), reg, new RegistryDeviceLocator(reg), info);
                return new Backend(settings, info);
            }, IsElevated());
        }
        else
        {
            r = Envelope.Error(ErrorCodes.NotSupported, "rktools-helper runs on Windows only.");
        }
        Console.Out.WriteLine(r.Line);
        return r.ExitCode;
    }

    [SupportedOSPlatform("windows")]
    private static bool IsElevated()
    {
        using WindowsIdentity id = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
    }
}
