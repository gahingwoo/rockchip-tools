// SPDX-License-Identifier: GPL-2.0-only
namespace RockchipTools.Core.Update;

// A file name in a release: Head, anything, Tail.
public sealed record AssetName(string Head, string Tail, string? Not = null)
{
    public bool Matches(string name) =>
        name.Length >= Head.Length + Tail.Length &&
        name.StartsWith(Head, StringComparison.Ordinal) &&
        name.EndsWith(Tail, StringComparison.Ordinal) &&
        (Not is null || !name.Contains(Not, StringComparison.Ordinal));

    // What stands between head and tail: the version, in most names.
    public string Middle(string name) => name[Head.Length..^Tail.Length];
}

// DirectWrite: the firmware lies in the eMMC, where Windows can write it.
public sealed record Board(
    string Id, string Name, string Soc, string ProductPart,
    string? FirmwareRepo, AssetName? Firmware, bool DirectWrite);

public static class Boards
{
    private const string Fw3576 = "gahingwoo/edk2-rk3576";

    // Any other RK3588 board: the SoC's own drivers, no firmware of ours.
    public const string OtherRk3588 = "rk3588";
    // Any other RK3576 board whose firmware is built from edk2-rk3576: the
    // same, with the drivers it boots from.
    public const string OtherRk3576 = "rk3576";

    public static readonly IReadOnlyList<Board> All =
    [
        new("tspi1m", "JLCLab (LCKFB) TaishanPi 1M", "RK3566", "TaishanPi 1M", "gahingwoo/quartz64_uefi",
            new("TAISHANPI-1M_EFI", ".img.gz"), true),
        new("tspi3m", "JLCLab (LCKFB) TaishanPi 3M", "RK3576", "TaishanPi 3M", Fw3576,
            new("TaishanPi3M-emmc-edk2-", ".img"), true),
        new("cm5io", "ArmSoM CM5-IO", "RK3576", "CM5-IO", Fw3576, new("CM5IO-emmc-edk2-", ".img"), true),
        new("rock4d", "Radxa ROCK 4D", "RK3576", "ROCK 4D", Fw3576, new("ROCK4D-spi-edk2-", ".img"), false),
        new("tspi4m", "JLCLab (LCKFB) TaishanPi 4M", "RK3588", "TaishanPi 4M", "gahingwoo/edk2-rk3588",
            new("tspi-4m_UEFI_Release_", ".img", "from-lba34"), true),
    ];

    // Every name a DriverBoard can have.
    public static IReadOnlyList<string> Ids { get; } = [.. All.Select(b => b.Id), OtherRk3588, OtherRk3576];

    // By the product name the firmware gives. Null when it is none of ours.
    public static Board? Find(string? product) =>
        string.IsNullOrEmpty(product)
            ? null
            : All.FirstOrDefault(b => product.Contains(b.ProductPart, StringComparison.OrdinalIgnoreCase));
}

// Something this program can update. Ids are fixed; the helper takes no other.
public sealed record Product(string Id, string Repo, IReadOnlyList<AssetName> Files, bool NeedsRights);

public static class Products
{
    public const string App = "app";
    public const string Drivers = "drivers";
    public const string Graphics = "graphics";
    public const string Npu = "npu";
    public const string Charsiu = "charsiu";
    public const string Firmware = "firmware";

    public const string AppRepo = "gahingwoo/rockchip-tools";
    public const string DriverRepo = "gahingwoo/woa-rockchip";
    public const string CharsiuRepo = "gahingwoo/charsiu-desktop";

    // Graphics and NPU drivers come in the driver package.
    public static string PackageOf(string id) => id is Graphics or Npu ? Drivers : id;

    // arch is "arm64" or "x64"; only the program itself exists for both.
    public static Product? Find(string id, Board? board, string arch) => id switch
    {
        App => new(id, AppRepo, [new("rockchip-tools-", $"-windows-{arch}.zip")], true),
        Drivers => new(id, DriverRepo,
            [new("rockchip-drivers-arm64-", ".zip"), new("rk3576-drivers-arm64-", ".zip")], true),
        Charsiu => new(id, CharsiuRepo, [new("charsiu-desktop_", "_arm64-setup.exe")], false),
        Firmware when board is { FirmwareRepo: string repo, Firmware: AssetName file } => new(id, repo, [file], true),
        _ => null,
    };

    // The repositories to ask for this board.
    public static IReadOnlyList<string> Repos(Board? board, bool arm64)
    {
        var list = new List<string> { AppRepo };
        if (arm64)
        {
            list.Add(DriverRepo);
            list.Add(CharsiuRepo);
            if (board?.FirmwareRepo is string fw) list.Add(fw);
        }
        return list;
    }

    // Every repository a release list may name.
    public static bool IsKnownRepo(string repo) =>
        repo is AppRepo or DriverRepo or CharsiuRepo || Boards.All.Any(b => b.FirmwareRepo == repo);
}
