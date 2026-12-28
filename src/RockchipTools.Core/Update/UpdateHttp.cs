// SPDX-License-Identifier: GPL-2.0-only
using System.Net;
using System.Net.Http.Headers;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;

namespace RockchipTools.Core.Update;

// The one place that talks to the network: https only, a neutral name, short
// time limits, and redirects only to where the first address may lead.
public sealed class UpdateHttp : IDisposable
{
    public const string GitHub = "https://github.com/";
    public const string GitHubApi = "https://api.github.com/";

    private const int MaxRedirects = 5;

    // Made for the first request, which is long after the window.
    private readonly Lazy<HttpClient> _client;

    public UpdateHttp(HttpMessageHandler? handler = null)
    {
        _client = new Lazy<HttpClient>(() =>
        {
            var client = new HttpClient(handler ?? NewHandler(), true) { Timeout = Timeout.InfiniteTimeSpan };
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "rockchip-tools");
            return client;
        });
    }

    // Until the answer begins, and between two pieces of it.
    public TimeSpan AnswerTimeout { get; init; } = TimeSpan.FromSeconds(12);
    public TimeSpan StallTimeout { get; init; } = TimeSpan.FromSeconds(30);

    public static SocketsHttpHandler NewHandler() => new()
    {
        AllowAutoRedirect = false,
        ConnectTimeout = TimeSpan.FromSeconds(8),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
    };

    // For the elevated helper: a certificate authority that only the signed in
    // user added does not count, the machine has to know it.
    public static SocketsHttpHandler NewMachineTrustHandler()
    {
        var handler = NewHandler();
        handler.UseCookies = false;
        handler.SslOptions = new SslClientAuthenticationOptions
        {
            RemoteCertificateValidationCallback = (_, _, chain, errors) =>
            {
                if (errors != SslPolicyErrors.None || chain is null || chain.ChainElements.Count == 0) return false;
                var root = chain.ChainElements[^1].Certificate;
                using var store = new X509Store(StoreName.Root, StoreLocation.LocalMachine);
                store.Open(OpenFlags.ReadOnly);
                return store.Certificates.Any(c => c.RawData.AsSpan().SequenceEqual(root.RawData));
            },
        };
        return handler;
    }

    // from: the first byte wanted, to: the last one, null for the rest.
    public async Task<HttpResponseMessage> GetAsync(Uri address, long? from, long? to, CancellationToken ct)
    {
        var origin = address;
        for (var n = 0; ; n++)
        {
            if (address.Scheme != Uri.UriSchemeHttps) throw new UpdateException("bad_address");
            using var request = new HttpRequestMessage(HttpMethod.Get, address);
            if (from is not null || to is not null) request.Headers.Range = new RangeHeaderValue(from, to);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(AnswerTimeout);
            HttpResponseMessage response;
            Work.Request();
            try
            {
                response = await _client.Value.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new UpdateException("offline", address.Host + ": no answer in time");
            }
            catch (HttpRequestException e)
            {
                throw new UpdateException("offline", address.Host + ": " + e.Message);
            }
            if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308)) return response;
            var next = response.Headers.Location;
            response.Dispose();
            if (next is null || n >= MaxRedirects) throw new UpdateException("bad_address", "too many redirects");
            next = new Uri(address, next);
            if (!MayRedirect(origin, next)) throw new UpdateException("bad_address", "redirect to " + next.Host);
            address = next;
        }
    }

    public static bool MayRedirect(Uri origin, Uri next)
    {
        if (next.Scheme != Uri.UriSchemeHttps) return false;
        if (next.Host == origin.Host) return true;
        return origin.Host switch
        {
            "api.github.com" => false,
            "github.com" => next.Host.EndsWith(".githubusercontent.com", StringComparison.Ordinal),
            // A mirror may keep its files elsewhere; what comes is compared
            // with a hash that is not the mirror's.
            _ => true,
        };
    }

    // A small file as a whole. Null when the server says there is none.
    public async Task<byte[]?> GetSmallAsync(Uri address, int limit, CancellationToken ct)
    {
        using var response = await GetAsync(address, null, null, ct).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            throw new UpdateException("rate_limited", address.Host);
        if (!response.IsSuccessStatusCode) throw new UpdateException("offline", $"{address.Host}: {(int)response.StatusCode}");
        await using var body = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var result = new MemoryStream();
        var buffer = new byte[65536];
        int n;
        while ((n = await ReadAsync(body, buffer, ct).ConfigureAwait(false)) > 0)
        {
            if (result.Length + n > limit) throw new UpdateException("bad_answer", "too large");
            result.Write(buffer, 0, n);
        }
        return result.ToArray();
    }

    // One piece of an answer, or "offline" when it breaks off or stalls.
    public async Task<int> ReadAsync(Stream body, Memory<byte> buffer, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(StallTimeout);
        try
        {
            return await body.ReadAsync(buffer, limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new UpdateException("offline", "the download stalled");
        }
        catch (Exception e) when (e is IOException or HttpRequestException)
        {
            throw new UpdateException("offline", e.Message);
        }
    }

    public void Dispose()
    {
        if (_client.IsValueCreated) _client.Value.Dispose();
    }
}

// The base addresses files may come from: GitHub, then the user's mirrors. A
// mirror has the same paths below its base address.
public static class Sources
{
    public const int MaxMirrors = 8;

    // Null when the text is no usable address. https only, no name or
    // password, no query. Ends with a slash.
    public static string? CleanMirror(string? text)
    {
        var s = text?.Trim() ?? "";
        if (s.Length is 0 or > 300) return null;
        if (!s.EndsWith('/')) s += "/";
        return Uri.TryCreate(s, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps &&
               u.UserInfo.Length == 0 && u.Query.Length == 0 && u.Fragment.Length == 0 && u.Host.Length > 0
            ? u.AbsoluteUri
            : null;
    }

    public static IReadOnlyList<string> Bases(IEnumerable<string> mirrors) =>
        mirrors.Select(CleanMirror).OfType<string>().Prepend(UpdateHttp.GitHub).Distinct().Take(MaxMirrors + 1).ToList();
}
