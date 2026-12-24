// SPDX-License-Identifier: GPL-2.0-only
namespace RockchipTools.Core.Firmware;

// Where the firmware of a board is released and how its files are named.
// The asset names are our best guess: change them here, nowhere else.
// FwClass null means: take the system firmware entry (FwType 1) of the ESRT.
public sealed record BoardRelease(
    string BoardId,
    string Soc,
    string Owner,
    string Repo,
    string ImageAsset,
    string CapsuleAsset,
    Guid? FwClass);

public static class BoardTable
{
    public const string ChecksumAsset = "SHA256SUMS";

    public static readonly IReadOnlyList<BoardRelease> Boards =
    [
        new("tspi1m", "RK3566", "gahingwoo", "edk2-rk3576", "tspi1m_UEFI.img", "tspi1m_capsule.zip", null),
        new("tspi3m", "RK3576", "gahingwoo", "edk2-rk3576", "tspi3m_UEFI.img", "tspi3m_capsule.zip", null),
        new("cm5io", "RK3576", "gahingwoo", "edk2-rk3576", "cm5io_UEFI.img", "cm5io_capsule.zip", null),
        new("rock4d", "RK3576", "gahingwoo", "edk2-rk3576", "rock4d_UEFI.img", "rock4d_capsule.zip", null),
        new("tspi4m", "RK3588", "gahingwoo", "edk2-rk3588", "tspi4m_UEFI.img", "tspi4m_capsule.zip", null),
    ];

    public static IEnumerable<string> KnownBoards => Boards.Select(b => b.BoardId);

    public static BoardRelease? Find(string boardId) =>
        Boards.FirstOrDefault(b => b.BoardId == boardId);

    // The board an asset file name belongs to, or null.
    public static string? BoardOfAsset(string assetName) =>
        Boards.FirstOrDefault(b =>
            string.Equals(b.ImageAsset, assetName, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(b.CapsuleAsset, assetName, StringComparison.OrdinalIgnoreCase))?.BoardId;

    // The ESRT entry that stands for the board's own firmware, or null.
    public static EsrtEntry? FirmwareEntry(BoardIdentity board, BoardRelease? row = null)
    {
        row ??= Find(board.BoardId);
        if (row?.FwClass is Guid g)
            return board.Esrt.FirstOrDefault(e => e.FwClass == g);
        return board.Esrt.FirstOrDefault(e => e.FwType == 1);
    }
}
