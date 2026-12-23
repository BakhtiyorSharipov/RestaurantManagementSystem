using System.Net;
using static RestaurantManagementSystem.Manager.Core.ReleasePolicy;

namespace RestaurantManagementSystem.Manager.Core;

public sealed class ReleaseClient(HttpClient http, ISignatureVerifier verifier)
{
    public async Task<ReleaseCheck> CheckAsync(Version? installed, CancellationToken token = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(35));
        var ct = timeout.Token;
        try
        {
            var listing = await ReadAsync($"https://api.github.com/repos/{Repository}/releases/latest", 512 * 1024, ct);
            var (version, digests) = ReadListing(listing);
            if (!digests.ContainsKey(SignatureName)) return new(ReleaseState.Unsigned, version);

            // Derive every URL locally. Never follow asset URLs supplied in a manifest.
            async Task<byte[]> Asset(string name, int limit)
            {
                var data = await ReadAsync($"https://github.com/{Repository}/releases/download/v{version}/{name}", limit, ct);
                MatchDigest(data, digests[name]);
                return data;
            }

            var sums = await Asset(Checksums, 1024);
            var signature = await Asset(SignatureName, 256 * 1024);
            await verifier.VerifyAsync(sums, signature, ct);
            var manifest = await Asset(Manifest, 32 * 1024);
            var commit = Validate(manifest, sums, version, digests);
            var state = installed is null ? ReleaseState.NoInstallation
                : version > installed ? ReleaseState.VerifiedNewer
                : version == installed ? ReleaseState.Current : ReleaseState.Older;
            return new(state, version, commit) { ManifestBytes = manifest, KitDigest = digests[Archive] };
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (OperationCanceledException) { return new(ReleaseState.Offline); }
        catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.TooManyRequests)
        {
            return new(ReleaseState.RateLimited);
        }
        catch (HttpRequestException e)
        {
            return new(e.StatusCode is null ? ReleaseState.Offline : ReleaseState.Unavailable);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // A malformed network response or an unverifiable signature must never enable an update.
            return new(ReleaseState.Invalid);
        }
    }

    private async Task<byte[]> ReadAsync(string url, int limit, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd("RMS-Manager/1.0");
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (response.StatusCode == HttpStatusCode.Forbidden &&
            response.Headers.TryGetValues("X-RateLimit-Remaining", out var remaining) && remaining.Contains("0"))
            throw new HttpRequestException("GitHub rate limit", null, HttpStatusCode.TooManyRequests);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > limit) throw new InvalidDataException();
        await using var input = await response.Content.ReadAsStreamAsync(ct);
        var buffer = new byte[limit + 1];
        var count = await input.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken: ct);
        if (count > limit) throw new InvalidDataException();
        return buffer[..count];
    }
}
