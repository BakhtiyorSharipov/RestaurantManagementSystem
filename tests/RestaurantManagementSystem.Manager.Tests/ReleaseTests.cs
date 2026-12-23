using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RestaurantManagementSystem.Manager.Core;
using static RestaurantManagementSystem.Manager.Core.ReleasePolicy;

namespace RestaurantManagementSystem.Manager.Tests;

public sealed class ReleaseTests
{
    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private sealed class Feed : HttpMessageHandler, ISignatureVerifier
    {
        public readonly Dictionary<string, byte[]> Files = new();
        public readonly List<string> Requests = [];
        public bool RejectSignature;
        public bool Offline;
        public bool Prerelease;
        public HttpStatusCode Status = HttpStatusCode.OK;

        public Feed(string version = "1.0.10")
        {
            Files[Manifest] = JsonSerializer.SerializeToUtf8Bytes(new
            {
                version,
                commit = new string('c', 40),
                references = new
                {
                    api = "ghcr.io/bakhtiyorsharipov/rms-api@sha256:" + new string('a', 64),
                    client = "ghcr.io/bakhtiyorsharipov/rms-client@sha256:" + new string('b', 64)
                },
                migrations = new[] { "20261212035528_InitialCreate" }
            });
            Files[Archive] = "zip"u8.ToArray();
            Files[SignatureName] = "test-signature"u8.ToArray();
            UpdateHashes();
        }

        public void UpdateHashes() => Files[Checksums] = Encoding.ASCII.GetBytes(
            $"{Hash(Files[Manifest])}  {Manifest}\r\n{Hash(Files[Archive])}  {Archive}\r\n");

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var url = request.RequestUri!.AbsoluteUri;
            Requests.Add(url);
            if (Offline) throw new HttpRequestException();
            byte[] data = url == $"https://api.github.com/repos/{Repository}/releases/latest"
                ? JsonSerializer.SerializeToUtf8Bytes(new
                {
                    draft = false,
                    prerelease = Prerelease,
                    tag_name = "v1.0.10",
                    assets = Files.Select(x => new { name = x.Key, state = "uploaded", digest = "sha256:" + Hash(x.Value) })
                })
                : Files[request.RequestUri.Segments.Last()];
            return Task.FromResult(new HttpResponseMessage(Status) { Content = new ByteArrayContent(data) });
        }

        public Task VerifyAsync(byte[] checksums, byte[] signature, CancellationToken token)
        {
            if (RejectSignature || !signature.SequenceEqual(Files[SignatureName]) || !checksums.SequenceEqual(Files[Checksums]))
                throw new InvalidDataException();
            return Task.CompletedTask;
        }

        public async Task<ReleaseCheck> Check(string? installed = "1.0.9")
        {
            using var http = new HttpClient(this, disposeHandler: false);
            return await new ReleaseClient(http, this).CheckAsync(ParseVersion(installed));
        }
    }

    [Theory]
    [InlineData("1.0.9", ReleaseState.VerifiedNewer)]
    [InlineData("1.0.10", ReleaseState.Current)]
    [InlineData("2.0.0", ReleaseState.Older)]
    [InlineData(null, ReleaseState.NoInstallation)]
    public async Task ComparesVerifiedVersions(string? installed, ReleaseState expected)
    {
        using var feed = new Feed();
        var result = await feed.Check(installed);
        Assert.Equal(expected, result.State);
        Assert.Equal(new Version(1, 0, 10), result.Latest);
        Assert.Equal(4, feed.Requests.Count);
        Assert.DoesNotContain(feed.Requests, url => url.Contains(Archive));
        Assert.All(feed.Requests.Skip(1), url => Assert.StartsWith($"https://github.com/{Repository}/releases/download/v1.0.10/", url));
    }

    [Fact]
    public async Task UnsignedLegacyReleaseCannotBecomeAnUpdate()
    {
        using var feed = new Feed();
        feed.Files.Remove(SignatureName);
        Assert.Equal(ReleaseState.Unsigned, (await feed.Check()).State);
        Assert.Single(feed.Requests);
    }

    [Fact]
    public async Task BadSignatureStopsBeforeReadingManifest()
    {
        using var feed = new Feed { RejectSignature = true };
        Assert.Equal(ReleaseState.Invalid, (await feed.Check()).State);
        Assert.DoesNotContain(feed.Requests, url => url.EndsWith(Manifest));
    }

    [Fact]
    public async Task ProductionVerifierRejectsMalformedBundle()
    {
        using var feed = new Feed();
        using var http = new HttpClient(feed);
        var result = await new ReleaseClient(http, new ProductionSignature()).CheckAsync(new Version(1,0,7));
        Assert.Equal(ReleaseState.Invalid, result.State);
    }

    [Theory]
    [InlineData("release.json")]
    [InlineData("RMS-Windows.zip")]
    public async Task ChangedAssetsDoNotMatchSignedHashes(string name)
    {
        using var feed = new Feed();
        feed.Files[name] = "changed"u8.ToArray();
        Assert.Equal(ReleaseState.Invalid, (await feed.Check()).State);
    }

    [Fact]
    public async Task RejectsVersionMismatchAndPrereleases()
    {
        using var feed = new Feed("1.0.11");
        Assert.Equal(ReleaseState.Invalid, (await feed.Check()).State);
        feed.Prerelease = true;
        Assert.Equal(ReleaseState.Invalid, (await feed.Check()).State);
    }

    [Theory]
    [InlineData("rms-api", "another-image")]
    [InlineData("sha256:", "latest:")]
    [InlineData("InitialCreate", "../")]
    [InlineData("\"version\":", "\"version\":\"1.0.10\",\"version\":")]
    public async Task RejectsInvalidManifestEvenWithMatchingHashes(string before, string after)
    {
        using var feed = new Feed();
        feed.Files[Manifest] = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(feed.Files[Manifest]).Replace(before, after));
        feed.UpdateHashes();
        Assert.Equal(ReleaseState.Invalid, (await feed.Check()).State);
    }

    [Fact]
    public async Task RejectsOversizedManifest()
    {
        using var feed = new Feed();
        feed.Files[Manifest] = new byte[32769];
        feed.UpdateHashes();
        Assert.Equal(ReleaseState.Invalid, (await feed.Check()).State);
    }

    [Fact]
    public async Task HandlesConnectivityAndRateLimits()
    {
        using var feed = new Feed { Offline = true };
        Assert.Equal(ReleaseState.Offline, (await feed.Check()).State);
        feed.Offline = false;
        feed.Status = HttpStatusCode.TooManyRequests;
        Assert.Equal(ReleaseState.RateLimited, (await feed.Check()).State);
        feed.Status = HttpStatusCode.NotFound;
        Assert.Equal(ReleaseState.Unavailable, (await feed.Check()).State);
    }

    [Theory]
    [InlineData("1.0.07")]
    [InlineData("1.2.3-beta")]
    [InlineData("1.2.3.0")]
    [InlineData("v1.2.3")]
    [InlineData("1.2.3\n")]
    public void RequiresCanonicalVersion(string value) => Assert.Null(ParseVersion(value));

    [Fact]
    public void ReadsOneConfiguredVersionOnly()
    {
        var folder = Directory.CreateTempSubdirectory();
        var path = Path.Combine(folder.FullName, ".env");
        try
        {
            Assert.Null(InstalledVersion(folder.FullName));
            File.WriteAllText(path, "OTHER=ignore\nRMS_VERSION=1.0.7\n");
            Assert.Equal(new Version(1,0,7), InstalledVersion(folder.FullName));
            File.AppendAllText(path, "RMS_VERSION=1.0.9\n");
            Assert.Null(InstalledVersion(folder.FullName));
        }
        finally { File.Delete(path); folder.Delete(); }
    }
}
