// SPDX-License-Identifier: GPL-2.0-only
namespace RockchipTools.Core.Update;

// Manifest and Signature: the bytes of a signed list, to hand on to the
// helper, which checks them again. Null when the list came from GitHub.
public sealed record LoadedCatalog(Catalog Catalog, byte[]? Manifest, byte[]? Signature);

public sealed class CatalogLoader(UpdateHttp http, IReadOnlyList<string> publicKeys, Func<DateTimeOffset>? clock = null)
{
    public const string ManifestPath = Products.AppRepo + "/releases/latest/download/updates.json";
    private const int MaxList = 8 << 20;

    // With a public key built in: the newest signed list any base address
    // has. Without one, or when no base has a list: GitHub's own answer.
    public async Task<LoadedCatalog> LoadAsync(
        IReadOnlyList<string> repos, IReadOnlyList<string> bases, CancellationToken ct)
    {
        if (publicKeys.Count > 0)
        {
            var tries = await Task.WhenAll(bases.Select(b => TrySignedAsync(b, ct))).ConfigureAwait(false);
            var best = tries.OfType<LoadedCatalog>().OrderByDescending(c => c.Catalog.Time).FirstOrDefault();
            if (best is not null) return best;
        }
        return new LoadedCatalog(await LoadGitHubAsync(repos, ct).ConfigureAwait(false), null, null);
    }

    public async Task<Catalog> LoadGitHubAsync(IReadOnlyList<string> repos, CancellationToken ct)
    {
        var answers = await Task.WhenAll(repos.Select(r => AskAsync(r, ct))).ConfigureAwait(false);
        if (answers.All(a => a.Error is not null)) throw answers[0].Error!;
        return new Catalog(answers.SelectMany(a => a.Releases).ToList(), false, (clock ?? (() => DateTimeOffset.UtcNow))())
        {
            Missing = answers.Where(a => a.Error is not null).Select(a => a.Repo).ToList(),
        };
    }

    private async Task<(string Repo, IReadOnlyList<Release> Releases, UpdateException? Error)> AskAsync(
        string repo, CancellationToken ct)
    {
        try
        {
            var json = await http.GetSmallAsync(
                new Uri($"{UpdateHttp.GitHubApi}repos/{repo}/releases?per_page=30"), MaxList, ct).ConfigureAwait(false);
            return (repo, json is null ? [] : CatalogFormat.ParseGitHub(repo, json), null);
        }
        catch (UpdateException e)
        {
            return (repo, [], e);
        }
    }

    private async Task<LoadedCatalog?> TrySignedAsync(string baseAddress, CancellationToken ct)
    {
        try
        {
            var manifest = http.GetSmallAsync(new Uri(baseAddress + ManifestPath), MaxList, ct);
            var signature = http.GetSmallAsync(new Uri(baseAddress + ManifestPath + ".sig"), 4096, ct);
            await Task.WhenAll(manifest, signature).ConfigureAwait(false);
            if (manifest.Result is not byte[] m || signature.Result is not byte[] s) return null;
            return new LoadedCatalog(CatalogFormat.ReadSigned(m, s, publicKeys), m, s);
        }
        catch (UpdateException)
        {
            return null;
        }
    }
}
