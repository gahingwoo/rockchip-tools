// SPDX-License-Identifier: GPL-2.0-only
using System.Net;
using System.Security.Cryptography;

namespace RockchipTools.Core.Update;

// Downloads one file into a folder of the user. The hash comes from the
// release list, so any base address may serve the bytes. A download that
// broke off goes on where it stopped, also in the next run.
public sealed class Downloader(UpdateHttp http, string folder)
{
    private const int TriesPerBase = 3;

    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(2);

    public string PathOf(ReleaseAsset asset) => Path.Combine(folder, asset.Sha256[..16] + "-" + asset.Name);

    public async Task<string> GetAsync(
        ReleaseAsset asset, IReadOnlyList<string> bases, IProgress<int>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(folder);
        var path = PathOf(asset);
        if (File.Exists(path))
        {
            if (new FileInfo(path).Length == asset.Size && await HashAsync(path, ct).ConfigureAwait(false) == asset.Sha256)
                return path;
            File.Delete(path);
        }
        var part = path + ".part";
        CheckSpace(asset.Size - (File.Exists(part) ? new FileInfo(part).Length : 0));

        UpdateException? last = null;
        foreach (var b in bases)
        {
            for (var n = 0; n < TriesPerBase; n++)
            {
                if (n > 0) await Task.Delay(RetryDelay, ct).ConfigureAwait(false);
                try
                {
                    await FetchAsync(new Uri(b + asset.Path), asset, part, progress, ct).ConfigureAwait(false);
                    if (await HashAsync(part, ct).ConfigureAwait(false) == asset.Sha256)
                    {
                        File.Move(part, path, true);
                        return path;
                    }
                    // Damaged or replaced: nothing of it is worth keeping.
                    File.Delete(part);
                    last = new UpdateException("hash_mismatch", asset.Name);
                    break;
                }
                catch (UpdateException e) when (e.Code is "offline" or "not_there" or "bad_address")
                {
                    if (last?.Code != "hash_mismatch") last = e;
                    if (e.Code != "offline") break;
                }
                catch (IOException e)
                {
                    throw new UpdateException("disk_error", e.Message);
                }
            }
        }
        throw last ?? new UpdateException("offline");
    }

    private async Task FetchAsync(
        Uri address, ReleaseAsset asset, string part, IProgress<int>? progress, CancellationToken ct)
    {
        var have = File.Exists(part) ? new FileInfo(part).Length : 0;
        if (have > asset.Size)
        {
            File.Delete(part);
            have = 0;
        }
        if (have == asset.Size) return;
        using var response = await http.GetAsync(address, have > 0 ? have : null, null, ct).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound) throw new UpdateException("not_there", address.Host);
        if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
        {
            File.Delete(part);
            throw new UpdateException("offline", address.Host + ": cannot go on with the download");
        }
        if (!response.IsSuccessStatusCode)
            throw new UpdateException("offline", $"{address.Host}: {(int)response.StatusCode}");
        // A server that does not know ranges sends the file from the start.
        var append = response.StatusCode == HttpStatusCode.PartialContent &&
                     response.Content.Headers.ContentRange?.From == have;
        if (response.StatusCode == HttpStatusCode.PartialContent && !append)
            throw new UpdateException("offline", address.Host + ": wrong part of the file");
        var done = append ? have : 0;

        await using var body = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        await using var file = new FileStream(part, append ? FileMode.Append : FileMode.Create, FileAccess.Write);
        var buffer = new byte[128 * 1024];
        var shown = -1;
        int n;
        while ((n = await http.ReadAsync(body, buffer, ct).ConfigureAwait(false)) > 0)
        {
            done += n;
            if (done > asset.Size)
            {
                file.SetLength(0);
                throw new UpdateException("not_there", address.Host + ": the file is longer than it should be");
            }
            await file.WriteAsync(buffer.AsMemory(0, n), ct).ConfigureAwait(false);
            var percent = (int)(done * 100 / asset.Size);
            if (percent != shown) progress?.Report(shown = percent);
        }
        if (done < asset.Size) throw new UpdateException("offline", address.Host + ": the download broke off");
    }

    // Other downloads than the ones named are of no use any more.
    public void Clean(IEnumerable<ReleaseAsset> keep)
    {
        if (!Directory.Exists(folder)) return;
        var names = keep.Select(PathOf).SelectMany(p => new[] { p, p + ".part" }).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var f in Directory.GetFiles(folder))
        {
            if (names.Contains(f)) continue;
            try { File.Delete(f); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    private void CheckSpace(long bytes)
    {
        try
        {
            if (new DriveInfo(Path.GetFullPath(folder)).AvailableFreeSpace < bytes + (100L << 20))
                throw new UpdateException("no_space");
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException) { }
    }

    public static async Task<string> HashAsync(string path, CancellationToken ct)
    {
        await using var f = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(f, ct).ConfigureAwait(false)).ToLowerInvariant();
    }
}

// A file on a server as a stream one can seek in, for reading a few small
// entries out of a large zip. Reads whole blocks and keeps them. What it
// reads is not checked against a hash: for showing, never for installing.
public sealed class RangeStream(UpdateHttp http, Uri address, long length, CancellationToken ct) : Stream
{
    private const int Block = 128 * 1024;
    private const int MaxBlocks = 120;

    private readonly Dictionary<long, byte[]> _blocks = [];
    private long _position;

    public override bool CanRead => true;
    public override bool CanSeek => true;
    public override bool CanWrite => false;
    public override long Length => length;
    public override long Position { get => _position; set => _position = value; }

    public override int Read(byte[] buffer, int offset, int count)
    {
        if (_position >= length || count == 0) return 0;
        var index = _position / Block;
        if (!_blocks.TryGetValue(index, out var data))
        {
            if (_blocks.Count >= MaxBlocks) throw new UpdateException("bad_answer", "too many pieces");
            _blocks[index] = data = Task.Run(() => FetchAsync(index), ct).GetAwaiter().GetResult();
        }
        var at = (int)(_position - (index * Block));
        var n = Math.Min(count, data.Length - at);
        Array.Copy(data, at, buffer, offset, n);
        _position += n;
        return n;
    }

    private async Task<byte[]> FetchAsync(long index)
    {
        var from = index * Block;
        var to = Math.Min(length, from + Block) - 1;
        using var response = await http.GetAsync(address, from, to, ct).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.PartialContent)
            throw new UpdateException("offline", $"{address.Host}: {(int)response.StatusCode}");
        await using var body = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        var data = new byte[to - from + 1];
        for (var have = 0; have < data.Length;)
        {
            var n = await http.ReadAsync(body, data.AsMemory(have), ct).ConfigureAwait(false);
            if (n == 0) throw new UpdateException("offline", address.Host + ": the answer broke off");
            have += n;
        }
        return data;
    }

    public override long Seek(long offset, SeekOrigin origin) => _position = origin switch
    {
        SeekOrigin.Begin => offset,
        SeekOrigin.Current => _position + offset,
        _ => length + offset,
    };

    public override void Flush() { }
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
