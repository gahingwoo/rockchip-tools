// SPDX-License-Identifier: GPL-2.0-only
using System.Security.Cryptography;

namespace RockchipTools.Core.Firmware;

public enum FirmwareStage { Checking, Downloading, Verifying, Installing, Done }

public sealed record FirmwareProgress(FirmwareStage Stage, int Percent);

public enum FirmwarePath { Capsule, DirectWrite }

// The elevated helper. InstallCapsulePackage stages the capsule so that the
// firmware applies it at the next restart, DirectWrite writes the image to
// the board's firmware area.
public interface IFirmwareHelper
{
    Task InstallCapsulePackageAsync(string infPath, CancellationToken ct = default);
    Task DirectWriteAsync(string imagePath, string boardId, CancellationToken ct = default);
}

public sealed class FakeFirmwareHelper : IFirmwareHelper
{
    public bool CapsuleFails { get; set; }
    public bool DirectWriteFails { get; set; }
    public List<string> Calls { get; } = [];

    public Task InstallCapsulePackageAsync(string infPath, CancellationToken ct = default)
    {
        Calls.Add($"capsule {infPath}");
        return CapsuleFails ? Task.FromException(new IOException("capsule install failed")) : Task.CompletedTask;
    }

    public Task DirectWriteAsync(string imagePath, string boardId, CancellationToken ct = default)
    {
        Calls.Add($"write {boardId} {imagePath}");
        return DirectWriteFails ? Task.FromException(new IOException("direct write failed")) : Task.CompletedTask;
    }
}

public enum UpdateState { UpToDate, UpdateAvailable, NoRelease }

// WarnSameEmmc: Windows runs from the eMMC the direct write goes to. The
// window must show a warning before it goes on; it is not a refusal.
public sealed record UpdatePlan(
    UpdateState State,
    BoardIdentity Board,
    FirmwareVersion? Installed,
    FirmwareRelease? Release,
    FirmwarePath Path,
    ReleaseAsset? Asset,
    bool WarnSameEmmc);

public enum ApplyOutcome { Installed, CapsuleFailedDirectWriteOffered, Failed }

// CapsuleFailedDirectWriteOffered: nothing was written. Ask the user, then
// call ApplyAsync again with a plan made by UpdatePlan.ToDirectWrite.
public sealed record ApplyResult(ApplyOutcome Outcome, FirmwarePath Path, bool RestartNeeded, string? Error);

public sealed class FirmwareRefusedException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

public sealed class FirmwareUpdater(IBoardProbe probe, IReleaseSource source, IFirmwareHelper helper)
{
    public async Task<UpdatePlan?> CheckAsync(bool includePreRelease = false, CancellationToken ct = default)
    {
        var board = await probe.ProbeAsync(ct).ConfigureAwait(false);
        if (board is null || BoardTable.Find(board.BoardId) is not BoardRelease row)
            return null;
        FirmwareVersion? have = FirmwareVersion.TryParse(board.FirmwareVersionText, out var installed)
            ? installed
            : null;
        var releases = await source.GetReleasesAsync(row, ct).ConfigureAwait(false);
        var newest = ReleasePicker.Newest(releases, row, includePreRelease);
        if (newest is null)
            return new UpdatePlan(UpdateState.NoRelease, board, have, null, FirmwarePath.DirectWrite, null, false);
        var state = have is not null && newest.Version.CompareTo(have) <= 0
            ? UpdateState.UpToDate
            : UpdateState.UpdateAvailable;
        var capsule = newest.Asset(row.CapsuleAsset);
        var useCapsule = capsule is not null && BoardTable.FirmwareEntry(board, row) is not null;
        return useCapsule
            ? new UpdatePlan(state, board, have, newest, FirmwarePath.Capsule, capsule, false)
            : ToDirectWrite(new UpdatePlan(state, board, have, newest, FirmwarePath.DirectWrite, null, false));
    }

    // The same release through the direct write path.
    public static UpdatePlan ToDirectWrite(UpdatePlan plan)
    {
        var row = BoardTable.Find(plan.Board.BoardId);
        var image = row is null ? null : plan.Release?.Asset(row.ImageAsset);
        return plan with { Path = FirmwarePath.DirectWrite, Asset = image, WarnSameEmmc = plan.Board.BootDiskIsEmmc };
    }

    // Downloads the plan's asset into folder and checks it. Returns the file path.
    public async Task<string> DownloadAsync(
        UpdatePlan plan, string folder, IProgress<FirmwareProgress>? progress = null, CancellationToken ct = default)
    {
        if (plan.Release is null || plan.Asset is null)
            throw new FirmwareRefusedException("no_asset", "The release has no file for this board");
        var asset = plan.Asset;
        var owner = BoardTable.BoardOfAsset(asset.Name);
        if (owner != plan.Board.BoardId)
            throw new FirmwareRefusedException("wrong_board", $"{asset.Name} is not for board {plan.Board.BoardId}");
        if (asset.Name != System.IO.Path.GetFileName(asset.Name))
            throw new FirmwareRefusedException("bad_name", "The asset name is not a plain file name");

        progress?.Report(new FirmwareProgress(FirmwareStage.Checking, 0));
        var sumsAsset = plan.Release.Asset(BoardTable.ChecksumAsset)
            ?? throw new FirmwareRefusedException("no_checksums", "The release has no SHA256SUMS file");
        string sums;
        await using (var s = await source.OpenAssetAsync(sumsAsset, ct).ConfigureAwait(false))
        using (var reader = new StreamReader(s))
            sums = await reader.ReadToEndAsync(ct).ConfigureAwait(false);
        var expected = FindChecksum(sums, asset.Name)
            ?? throw new FirmwareRefusedException("no_checksum_line", $"SHA256SUMS has no line for {asset.Name}");

        Directory.CreateDirectory(folder);
        var path = System.IO.Path.Combine(folder, asset.Name);
        var part = path + ".part";
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using (var input = await source.OpenAssetAsync(asset, ct).ConfigureAwait(false))
        await using (var output = File.Create(part))
        {
            var buffer = new byte[81920];
            long done = 0;
            var last = -1;
            int n;
            while ((n = await input.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                sha.AppendData(buffer, 0, n);
                await output.WriteAsync(buffer.AsMemory(0, n), ct).ConfigureAwait(false);
                done += n;
                var percent = asset.SizeBytes > 0 ? (int)Math.Min(100, done * 100 / asset.SizeBytes) : 0;
                if (percent != last)
                    progress?.Report(new FirmwareProgress(FirmwareStage.Downloading, last = percent));
            }
        }

        progress?.Report(new FirmwareProgress(FirmwareStage.Verifying, 100));
        var actual = Convert.ToHexString(sha.GetHashAndReset());
        if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(part);
            throw new FirmwareRefusedException("checksum_mismatch", $"{asset.Name} does not match SHA256SUMS");
        }
        File.Move(part, path, true);
        return path;
    }

    // filePath: for the capsule path the .inf of the unpacked package, for
    // direct write the image. A failed capsule install never turns into a
    // direct write by itself: the result says that it is on offer.
    public async Task<ApplyResult> ApplyAsync(
        UpdatePlan plan, string filePath, IProgress<FirmwareProgress>? progress = null, CancellationToken ct = default)
    {
        progress?.Report(new FirmwareProgress(FirmwareStage.Installing, 0));
        try
        {
            if (plan.Path == FirmwarePath.Capsule)
                await helper.InstallCapsulePackageAsync(filePath, ct).ConfigureAwait(false);
            else
                await helper.DirectWriteAsync(filePath, plan.Board.BoardId, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            var canWrite = plan.Path == FirmwarePath.Capsule && ToDirectWrite(plan).Asset is not null;
            return new ApplyResult(
                canWrite ? ApplyOutcome.CapsuleFailedDirectWriteOffered : ApplyOutcome.Failed,
                plan.Path, false, e.Message);
        }
        progress?.Report(new FirmwareProgress(FirmwareStage.Done, 100));
        return new ApplyResult(ApplyOutcome.Installed, plan.Path, true, null);
    }

    // Lines of sha256sum: "<64 hex>  name" or "<64 hex> *name".
    public static string? FindChecksum(string sums, string fileName)
    {
        foreach (var raw in sums.Split('\n'))
        {
            var line = raw.Trim();
            var space = line.IndexOf(' ');
            if (space != 64)
                continue;
            var name = line[space..].Trim().TrimStart('*');
            if (name.StartsWith("./", StringComparison.Ordinal))
                name = name[2..];
            if (name == fileName && line[..64].All(Uri.IsHexDigit))
                return line[..64];
        }
        return null;
    }
}
