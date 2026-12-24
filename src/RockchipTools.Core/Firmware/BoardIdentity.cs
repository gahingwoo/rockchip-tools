// SPDX-License-Identifier: GPL-2.0-only
namespace RockchipTools.Core.Firmware;

// One row of the EFI System Resource Table. FwType 1 is system firmware.
public sealed record EsrtEntry(
    Guid FwClass,
    uint FwType,
    uint FwVersion,
    uint LowestSupportedFwVersion,
    uint LastAttemptVersion,
    uint LastAttemptStatus);

// BoardId is one of BoardTable.KnownBoards.
public sealed record BoardIdentity(
    string BoardId,
    string Soc,
    string? FirmwareVersionText,
    uint? FirmwareVersion,
    IReadOnlyList<EsrtEntry> Esrt,
    bool BootDiskIsEmmc);

public interface IBoardProbe
{
    // Null when the machine is not one of our boards.
    Task<BoardIdentity?> ProbeAsync(CancellationToken ct = default);
}

public sealed class FakeBoardProbe(BoardIdentity? identity) : IBoardProbe
{
    public BoardIdentity? Identity { get; set; } = identity;

    public Task<BoardIdentity?> ProbeAsync(CancellationToken ct = default) =>
        Task.FromResult(Identity);
}

// TODO: real probe. SMBIOS product name gives the board, the registry key
// HKLM\HARDWARE\UEFI\ESRT\{FwClass} gives Type, Version, LowestSupportedVersion,
// LastAttemptVersion and LastAttemptStatus, the boot disk bus type tells eMMC.
public sealed class WindowsBoardProbe : IBoardProbe
{
    public Task<BoardIdentity?> ProbeAsync(CancellationToken ct = default) =>
        throw new NotImplementedException("Windows board probe is not written yet");
}
