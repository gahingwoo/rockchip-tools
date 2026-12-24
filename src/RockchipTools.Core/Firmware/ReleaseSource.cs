// SPDX-License-Identifier: GPL-2.0-only
using System.Text.Json;

namespace RockchipTools.Core.Firmware;

public sealed record ReleaseAsset(string Name, string Url, long SizeBytes);

public sealed record FirmwareRelease(
    string Tag,
    FirmwareVersion Version,
    IReadOnlyList<ReleaseAsset> Assets)
{
    public ReleaseAsset? Asset(string name) =>
        Assets.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));
}

public interface IReleaseSource
{
    // All releases with a tag we can read as a version, newest first.
    Task<IReadOnlyList<FirmwareRelease>> GetReleasesAsync(BoardRelease board, CancellationToken ct = default);
    Task<Stream> OpenAssetAsync(ReleaseAsset asset, CancellationToken ct = default);
}

public static class ReleasePicker
{
    // Newest release that carries the board's image. Pre-release tags are
    // skipped unless asked for.
    public static FirmwareRelease? Newest(
        IEnumerable<FirmwareRelease> releases, BoardRelease board, bool includePreRelease = false) =>
        releases
            .Where(r => includePreRelease || !r.Version.IsPreRelease)
            .Where(r => r.Asset(board.ImageAsset) is not null)
            .OrderByDescending(r => r.Version)
            .FirstOrDefault();
}

public sealed class GitHubReleaseSource : IReleaseSource
{
    private readonly HttpClient _http;

    public GitHubReleaseSource(HttpMessageHandler? handler = null)
    {
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("rockchip-tools");
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    public async Task<IReadOnlyList<FirmwareRelease>> GetReleasesAsync(
        BoardRelease board, CancellationToken ct = default)
    {
        var url = $"https://api.github.com/repos/{board.Owner}/{board.Repo}/releases?per_page=30";
        using var response = await _http.GetAsync(url, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        return Parse(json);
    }

    public async Task<Stream> OpenAssetAsync(ReleaseAsset asset, CancellationToken ct = default)
    {
        var response = await _http
            .GetAsync(asset.Url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
    }

    public static IReadOnlyList<FirmwareRelease> Parse(string json)
    {
        var list = new List<FirmwareRelease>();
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            return list;
        foreach (var r in doc.RootElement.EnumerateArray())
        {
            if (r.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True)
                continue;
            if (!r.TryGetProperty("tag_name", out var tagProp) || tagProp.GetString() is not string tag)
                continue;
            if (!FirmwareVersion.TryParse(tag, out var version))
                continue;
            // GitHub's own pre-release mark counts even when the tag looks final.
            if (!version.IsPreRelease && r.TryGetProperty("prerelease", out var pre)
                && pre.ValueKind == JsonValueKind.True)
                version = version with { PreRelease = "prerelease" };
            var assets = new List<ReleaseAsset>();
            if (r.TryGetProperty("assets", out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                foreach (var a in arr.EnumerateArray())
                {
                    var name = a.TryGetProperty("name", out var n) ? n.GetString() : null;
                    var link = a.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
                    long size = a.TryGetProperty("size", out var s) && s.TryGetInt64(out var v) ? v : 0;
                    if (name is not null && link is not null)
                        assets.Add(new ReleaseAsset(name, link, size));
                }
            }
            list.Add(new FirmwareRelease(tag, version, assets));
        }
        return list.OrderByDescending(x => x.Version).ToList();
    }
}
