// SPDX-License-Identifier: GPL-2.0-only
using System.Security.Cryptography;
using System.Text.Json;

namespace RockchipTools.Core.Update;

public sealed class UpdateException(string code, string? detail = null) : Exception(detail ?? code)
{
    // snake_case; the window has a text for each.
    public string Code { get; } = code;
}

// Path is relative to a base address: owner/repo/releases/download/tag/name.
public sealed record ReleaseAsset(string Name, string Path, long Size, string Sha256);

public sealed record Release(
    string Repo, string Tag, ReleaseVersion? Version, bool PreRelease, IReadOnlyList<ReleaseAsset> Assets);

// A release that has the file of a product.
public sealed record Offer(Release Release, ReleaseAsset Asset, ReleaseVersion Version);

// The known releases with the SHA-256 of their files. It comes from GitHub
// itself over TLS, or is signed. Nothing in it comes from a mirror unsigned.
public sealed record Catalog(IReadOnlyList<Release> Releases, bool Signed, DateTimeOffset Time)
{
    // Repositories that did not answer.
    public IReadOnlyList<string> Missing { get; init; } = [];

    // Not offered.
    public IReadOnlyList<Withdrawn> Withdrawn { get; init; } = [];

    public IEnumerable<Offer> Offers(Product product)
    {
        foreach (var release in Releases.Where(r => r.Repo == product.Repo))
        {
            foreach (var file in product.Files)
            {
                if (release.Assets.FirstOrDefault(a => file.Matches(a.Name)) is not ReleaseAsset asset) continue;
                // The rolling "ci" release has its version in the file name only.
                if ((release.Version ?? ReleaseVersion.Parse(file.Middle(asset.Name))) is ReleaseVersion v &&
                    !Withdrawn.Any(w => w.Product == product.Id && w.Version == v))
                    yield return new Offer(release, asset, v);
                break;
            }
        }
    }

    public Offer? Newest(Product product, bool preReleases) =>
        Offers(product)
            .Where(o => preReleases || !(o.Release.PreRelease || o.Version.IsPreRelease))
            .OrderByDescending(o => o.Version)
            .FirstOrDefault();

    public Offer? Exact(Product product, string version) =>
        Offers(product).FirstOrDefault(o => o.Version.ToString() == version);
}

public static class CatalogFormat
{
    private const int MaxReleases = 200;
    private const int MaxAssets = 200;

    // GitHub's answer to /repos/{repo}/releases. Its addresses are not used:
    // the path is made from the tag and the name.
    public static IReadOnlyList<Release> ParseGitHub(string repo, byte[] json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var list = new List<Release>();
            foreach (var r in doc.RootElement.EnumerateArray().Take(MaxReleases))
            {
                if (Flag(r, "draft")) continue;
                if (ReadRelease(repo, Text(r, "tag_name"), Flag(r, "prerelease"), r, a =>
                    Text(a, "digest") is string d && d.StartsWith("sha256:", StringComparison.Ordinal) ? d[7..] : null)
                    is Release release) list.Add(release);
            }
            return list;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException)
        {
            throw new UpdateException("bad_answer", e.Message);
        }
    }

    // {"schema":1,"issued":"2026-01-02T03:04:05Z","releases":[{"repo","tag",
    //  "prerelease","assets":[{"name","size","sha256"}]}]}
    // signature: base64 of an ECDSA P-256 SHA-256 signature (DER) over the
    // bytes of the file, as "openssl dgst -sha256 -sign" makes it.
    public static Catalog ReadSigned(byte[] manifest, byte[] signature, IReadOnlyList<string> publicKeys)
    {
        if (!IsSigned(manifest, signature, publicKeys)) throw new UpdateException("bad_signature");
        try
        {
            using var doc = JsonDocument.Parse(manifest);
            var root = doc.RootElement;
            if (root.GetProperty("schema").GetInt32() != 1) throw new UpdateException("bad_answer", "schema");
            var list = new List<Release>();
            foreach (var r in root.GetProperty("releases").EnumerateArray().Take(MaxReleases))
            {
                var repo = Text(r, "repo");
                if (repo is null || !Products.IsKnownRepo(repo)) continue;
                if (ReadRelease(repo, Text(r, "tag"), Flag(r, "prerelease"), r, a => Text(a, "sha256")) is Release release)
                    list.Add(release);
            }
            return new Catalog(list, true, root.GetProperty("issued").GetDateTimeOffset());
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or KeyNotFoundException)
        {
            throw new UpdateException("bad_answer", e.Message);
        }
    }

    public static bool IsSigned(byte[] data, byte[] signature, IReadOnlyList<string> publicKeys)
    {
        byte[] sig;
        try { sig = Convert.FromBase64String(System.Text.Encoding.ASCII.GetString(signature).Trim()); }
        catch (FormatException) { return false; }
        foreach (var key in publicKeys)
        {
            try
            {
                using var ec = ECDsa.Create();
                ec.ImportSubjectPublicKeyInfo(Convert.FromBase64String(key), out _);
                if (ec.VerifyData(data, sig, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence)) return true;
            }
            catch (CryptographicException) { }
        }
        return false;
    }

    private static Release? ReadRelease(
        string repo, string? tag, bool preRelease, JsonElement release, Func<JsonElement, string?> hash)
    {
        if (!IsPlain(tag) || !release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
            return null;
        var files = new List<ReleaseAsset>();
        foreach (var a in assets.EnumerateArray().Take(MaxAssets))
        {
            var name = Text(a, "name");
            var sha = hash(a);
            // A file without a hash is a file we cannot check: not offered.
            if (!IsPlain(name) || sha is null || sha.Length != 64 || !sha.All(char.IsAsciiHexDigit)) continue;
            if (!a.TryGetProperty("size", out var s) || !s.TryGetInt64(out var size) || size <= 0) continue;
            files.Add(new ReleaseAsset(name!, $"{repo}/releases/download/{tag}/{name}", size, sha.ToLowerInvariant()));
        }
        return new Release(repo, tag!, ReleaseVersion.Parse(tag), preRelease, files);
    }

    // One part of an address or a file name, nothing that leaves it.
    private static bool IsPlain(string? s) =>
        s is { Length: > 0 and <= 160 } && s[0] != '.' &&
        s.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-');

    private static bool Flag(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    private static string? Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
