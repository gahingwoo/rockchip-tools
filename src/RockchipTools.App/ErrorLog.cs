// SPDX-License-Identifier: GPL-2.0-only
namespace RockchipTools.App;

// What went wrong, for a report: %LOCALAPPDATA%\Rockchip Tools\error.log.
internal static class ErrorLog
{
    public static string Folder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Core.Update.AppLayout.FolderName);

    public static void Write(Exception e)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            string file = Path.Combine(Folder, "error.log");
            if (File.Exists(file) && new FileInfo(file).Length > 1 << 20) File.Delete(file);
            File.AppendAllText(file, $"{DateTime.Now:s} {AppVersion.Text}\n{e}\n\n");
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
    }
}
