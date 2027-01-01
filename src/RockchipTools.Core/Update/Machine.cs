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
    // %SystemRoot%\System32\acpitabl.dat, one more ACPI table for Windows. Null: not looked at.
    public string? AcpiTable { get; init; }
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

    // A name alone is not enough: with the graphics device of another chip it is
    // some other board with a similar name.
    public Board? Board => IsArm64 && !PlaysOther && Boards.Find(Product) is Board b && !HasOtherGraphics(b.Soc) ? b : null;

    // HKLM\SOFTWARE\Rockchip Tools\Test, OtherBoard = 1: one of our boards takes
    // the way of boards nobody here has. No release does that, only a
    // development build such as 0.1.2-ci.7.
    public const string TestKey = @"SOFTWARE\Rockchip Tools\Test";
    private bool PlaysOther => AppVersion.Contains('-') && LocalMachine.ReadDword(TestKey, "OtherBoard") == 1;

    // The table of the driver package gives its devices the number 9. Windows
    // still knows them when the table is gone.
    private IReadOnlyList<string> Rk3588Graphics => LocalMachine.SubKeyNames(RegistryPaths.Enum + @"\ACPI\RKCP7410");
    private bool HasOwnRk3588Graphics => Describes("RKCP7410") && (Rk3588Graphics.Count == 0 || Rk3588Graphics.Any(n => n != "9"));
    private bool HasRk3588Graphics => HasOwnRk3588Graphics || (Describes("RKCP7410") && (AcpiTable is null || File.Exists(AcpiTable)));

    // Without a graphics device: the eight cores that only this chip has, and a
    // firmware that names it or its devices.
    private bool IsRk3588Chip
    {
        get
        {
            const string cpus = @"HARDWARE\DESCRIPTION\System\CentralProcessor";
            var cores = LocalMachine.SubKeyNames(cpus).Select(n => Text($@"{cpus}\{n}", "Identifier") ?? "").ToList();
            int Count(string model) => cores.Count(c => c.StartsWith("ARM", StringComparison.OrdinalIgnoreCase) && c.Contains($" Model {model} ", StringComparison.OrdinalIgnoreCase));
            return cores.Count == 8 && Count("D05") == 4 && Count("D0B") == 4 &&
                ((Text(cpus + @"\0", "ProcessorNameString") ?? "").Contains("RK3588", StringComparison.OrdinalIgnoreCase) ||
                 LocalMachine.SubKeyNames(RegistryPaths.Enum + @"\ACPI").Any(k => k.StartsWith("RKCP", StringComparison.OrdinalIgnoreCase)));
        }
    }

    private const string Control = @"SYSTEM\CurrentControlSet\Control";
    public bool SecureBoot => LocalMachine.ReadDword(Control + @"\SecureBoot\State", "UEFISecureBootEnabled") == 1;
    // Of the Windows that runs, not of the next start.
    public bool TestSigning => (LocalMachine.ReadString(Control, "SystemStartOptions") ?? "").Split(' ').Contains("TESTSIGNING", StringComparer.OrdinalIgnoreCase);
    // The drive of Windows, for hiberfil.sys. Null: not looked at.
    public string? SystemDrive { get; init; }
    public bool Hibernation => SystemDrive is string d && Directory.Exists(d) &&
        Directory.EnumerateFiles(d, "hiberfil.sys", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = true }).Any();

    // A GPU of an RK3588 board of others that no driver has taken yet: the first
    // installation. One with somebody else's driver is not waiting for ours.
    public bool WaitsForFirstDrivers => DriverBoard == Boards.OtherRk3588 && Rk3588Graphics.All(n =>
        string.IsNullOrEmpty(LocalMachine.ReadString($@"{RegistryPaths.Enum}\ACPI\RKCP7410\{n}", "Service")));

    // An RK3588 or RK3588S board that is none of ours (OtherBoard.cs).
    public bool IsOtherRk3588 => KnownAs == Boards.OtherRk3588;

    // For people: "Radxa ROCK 5B".
    public string FullName => Text(RegistryPaths.Bios, "SystemManufacturer") is string m && !Product.Contains(m, StringComparison.OrdinalIgnoreCase)
        ? $"{m} {Product}".Trim() : Product;
    private bool HasRk3576Graphics => Describes("RKCP7402");

    // Windows also remembers the devices of a board its disk was in before, so
    // the one of the board's own chip counts more.
    private bool HasOtherGraphics(string soc) => soc != "RK3588" ? HasRk3588Graphics || (soc != "RK3576" && HasRk3576Graphics && !Describes("RKCP6402"))
        : HasRk3576Graphics && !HasRk3588Graphics;

    private bool Describes(string hardware) => LocalMachine.SubKeyNames(RegistryPaths.Enum + @"\ACPI").Any(k =>
        k.Equals(hardware, StringComparison.OrdinalIgnoreCase));

    // The board name the driver package knows; null where it installs nothing.
    // One without a graphics device has to be set up first.
    public string? DriverBoard => KnownAs is Boards.OtherRk3576 && !TakesOtherRk3576() ? null
        : KnownAs is Boards.OtherRk3588 && !HasRk3588Graphics ? null : KnownAs;

    // The same without asking whether that is open: the control file has the
    // answer below this name. Other boards are known by the graphics device
    // their firmware describes.
    public string? KnownAs => Board?.Id ?? (!IsArm64 ? null
        : HasRk3588Graphics ? Boards.OtherRk3588
        : HasRk3576Graphics ? Boards.OtherRk3576
        : IsRk3588Chip ? Boards.OtherRk3588 : null);

    // RK3566, RK3576 or RK3588; null when this is no Rockchip board.
    public string? Soc => Board?.Soc ?? (IsOtherRk3588 ? "RK3588" : null) ?? DriverBoard switch
    {
        Boards.OtherRk3576 => "RK3576",
        _ => null,
    };

    // The Wi-Fi chip of the ROCK 4D has no driver the fix could put right, and of
    // a board we do not know the chip is not known.
    public bool HasWifiFix => Board?.Id is not (null or "rock4d");

    // The RK3566 has an NPU, but there is no driver for it.
    // What the GPU table gives a board has none either.
    public bool HasNpu => Soc is "RK3576" or "RK3588" && (!IsOtherRk3588 || HasOwnRk3588Graphics || Describes("RKCP3588"));

    public IReadOnlyList<InstalledDriver> Drivers() => InstalledDrivers.Read(LocalMachine, InfFolder, DriverStore, Memory);

    // Charsiu Desktop installs for the whole computer since 0.4.1, for one user before.
    private const string CharsiuKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Charsiu Desktop";

    private (string Program, string? Version)? CharsiuDesktop
    {
        get
        {
            foreach (var registry in new[] { LocalMachine, CurrentUser })
            {
                if (registry.ReadString(CharsiuKey, "InstallLocation")?.Trim('"') is not { Length: > 0 } folder) continue;
                var file = Path.Combine(folder, "charsiu-desktop.exe");
                if (File.Exists(file)) return (file, registry.ReadString(CharsiuKey, "DisplayVersion"));
            }
            return null;
        }
    }

    public string? CharsiuVersion => CharsiuDesktop?.Version;

    public string? CharsiuProgram => CharsiuDesktop?.Program;

    public static bool IsBelow(string path, string parent)
    {
        var p = Path.TrimEndingDirectorySeparator(Path.GetFullPath(parent)) + Path.DirectorySeparatorChar;
        return Path.GetFullPath(path).StartsWith(p, StringComparison.OrdinalIgnoreCase);
    }

    private string? Text(string key, string name) => LocalMachine.ReadString(key, name) is { Length: > 0 } s ? s.Trim() : null;
}
