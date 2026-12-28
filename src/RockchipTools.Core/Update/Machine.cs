// SPDX-License-Identifier: GPL-2.0-only
using System.Globalization;

namespace RockchipTools.Core.Update;

// What this computer is and what is installed on it, read from Windows each
// time. Paths and registry are given, so tests can make one up.
public sealed class Machine
{
    public required IRegistry LocalMachine { get; init; }
    public required IRegistry CurrentUser { get; init; }
    public required string InfFolder { get; init; }
    public required string DriverStore { get; init; }
    public required string ProgramFiles { get; init; }
    // "arm64" or "x64"
    public required string Arch { get; init; }
    public required string AppVersion { get; init; }
    // For the window only, which asks for the drivers several times.
    public InfMemory? Memory { get; init; }

    public bool IsArm64 => Arch == "arm64";

    public string Product => Text(RegistryPaths.Bios, "SystemProductName") ?? "";
    public string? FirmwareText => Text(RegistryPaths.Bios, "BIOSVersion");
    public string? FirmwareDate => Text(RegistryPaths.Bios, "BIOSReleaseDate");
    public string? WindowsEdition => Text(RegistryPaths.CurrentVersion, "EditionID");

    public int WindowsBuild =>
        int.TryParse(Text(RegistryPaths.CurrentVersion, "CurrentBuildNumber"), NumberStyles.None,
            CultureInfo.InvariantCulture, out var b) ? b : 0;

    public Board? Board => IsArm64 ? Boards.Find(Product) : null;

    // The board name the driver package knows. Other RK3588 boards are known
    // by the graphics device their firmware describes.
    public string? DriverBoard =>
        Board?.Id ?? (IsArm64 && LocalMachine.SubKeyNames(RegistryPaths.Enum + @"\ACPI").Any(k =>
            k.Equals("RKCP7410", StringComparison.OrdinalIgnoreCase)) ? Boards.OtherRk3588 : null);

    // RK3566, RK3576 or RK3588; null when this is no Rockchip board.
    public string? Soc => Board?.Soc ?? (DriverBoard is not null ? "RK3588" : null);

    // The RK3566 has an NPU, but there is no driver for it.
    public bool HasNpu => Soc is "RK3576" or "RK3588";

    public IReadOnlyList<InstalledDriver> Drivers() => InstalledDrivers.Read(LocalMachine, InfFolder, DriverStore, Memory);

    // Charsiu Desktop installs itself for one user.
    public string? CharsiuVersion
    {
        get
        {
            const string key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Charsiu Desktop";
            var folder = CurrentUser.ReadString(key, "InstallLocation")?.Trim('"');
            return folder is not null && File.Exists(Path.Combine(folder, "charsiu-desktop.exe"))
                ? CurrentUser.ReadString(key, "DisplayVersion")
                : null;
        }
    }

    public static bool IsBelow(string path, string parent)
    {
        var p = Path.TrimEndingDirectorySeparator(Path.GetFullPath(parent)) + Path.DirectorySeparatorChar;
        return Path.GetFullPath(path).StartsWith(p, StringComparison.OrdinalIgnoreCase);
    }

    private string? Text(string key, string name) => LocalMachine.ReadString(key, name) is { Length: > 0 } s ? s.Trim() : null;
}
