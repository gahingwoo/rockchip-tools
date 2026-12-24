// SPDX-License-Identifier: GPL-2.0-only
using RockchipTools.Core;
using RockchipTools.Platform;

namespace RockchipTools.Cli;

public static class Program
{
    public static int Main(string[] args)
    {
        Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        CommandResult r;
        if (OperatingSystem.IsWindows())
        {
            r = Commands.RunCli(args, () =>
            {
                IRegistry reg = new WindowsRegistry();
                ISystemInfo info = new RegistrySystemInfo(reg);
                var settings = new SettingsService(
                    SettingsFile.LoadEmbedded(), reg, new RegistryDeviceLocator(reg), info);
                return new Backend(settings, info);
            });
        }
        else
        {
            r = Envelope.Error(ErrorCodes.NotSupported, "rktools runs on Windows only.");
        }
        Console.Out.WriteLine(r.Line);
        return r.ExitCode;
    }
}
