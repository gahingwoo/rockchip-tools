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
    // Is RemoteControl.AnyRk3576 open? The window asks the control file. The
    // elevated helper does not know that file and installs what the window,
    // where it is open, asked for.
    public Func<bool> TakesOtherRk3576 { get; init; } = () => false;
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

    // The board name the driver package knows. Other boards are known by the
    // graphics device their firmware describes.
    public string? DriverBoard => Board?.Id ?? (IsArm64 ? OtherBoard() : null);

    private string? OtherBoard()
    {
        var acpi = LocalMachine.SubKeyNames(RegistryPaths.Enum + @"\ACPI").ToHashSet(StringComparer.OrdinalIgnoreCase);
        return acpi.Contains("RKCP7410") ? Boards.OtherRk3588
            : acpi.Contains("RKCP7402") && TakesOtherRk3576() ? Boards.OtherRk3576 : null;
    }

    // RK3566, RK3576 or RK3588; null when this is no Rockchip board.
    public string? Soc => Board?.Soc ?? DriverBoard switch
    {
        Boards.OtherRk3588 => "RK3588",
        Boards.OtherRk3576 => "RK3576",
        _ => null,
    };

    // The Wi-Fi chip of the ROCK 4D has no driver the fix could put right, and
    // the package has none for the module of an RK3576 board we do not know.
    public bool HasWifiFix => DriverBoard is not (null or "rock4d" or Boards.OtherRk3576);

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
