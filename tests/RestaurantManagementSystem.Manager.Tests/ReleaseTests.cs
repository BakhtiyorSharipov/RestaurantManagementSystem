using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RestaurantManagementSystem.Manager.Core;
using static RestaurantManagementSystem.Manager.Core.ReleasePolicy;

namespace RestaurantManagementSystem.Manager.Tests;

public sealed class ReleaseTests
{
    [Fact]
    public void InstallationDetectsChangedExecutableAndMissingRecordWithoutHelper()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var app = Path.Combine(folder.FullName, "RMS-Manager.exe");
            var script = Path.Combine(folder.FullName, "maintenance.ps1");
            byte[] bytes = [1,2,3];
            File.WriteAllBytes(app, bytes);

            Assert.Throws<FileNotFoundException>(() => ManagerFiles.VerifyInstallation(app));
            ManagerFiles.RecordInstallation(app, bytes);
            ManagerFiles.VerifyInstallation(app);
            File.WriteAllBytes(app, [3,2,1]);
            Assert.Throws<InvalidDataException>(() => ManagerFiles.VerifyInstallation(app));
            File.WriteAllBytes(app, bytes);
            ManagerFiles.VerifyInstallation(app);
            File.WriteAllBytes(script, [5,4]);
            ManagerFiles.VerifyInstallation(app);
            File.WriteAllText(app + ".sha256", new string('0', 64));
            Assert.Throws<InvalidDataException>(() => ManagerFiles.VerifyInstallation(app));
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void ResolveBothDesktopLayoutsWithoutChangingWindows()
    {
        var system = Path.GetFullPath("ProgramFiles");
        var local = Path.GetFullPath("LocalAppData");
        var perUser = Path.Combine(local, "Programs", "DockerDesktop");
        var userOnly = DockerPaths.Resolve(system, local, f => f.StartsWith(perUser, StringComparison.Ordinal));
        Assert.Equal(Path.Combine(perUser, "Docker Desktop.exe"), userOnly.Desktop);
        Assert.Equal(Path.Combine(perUser, "resources", "bin", "docker.exe"), userOnly.Cli);
        Assert.Equal(Path.Combine(system, "Docker", "Docker", "Docker Desktop.exe"),
            DockerPaths.Resolve(system, local, _ => true).Desktop);
        Assert.Null(DockerPaths.Resolve(system, local, _ => false).Desktop);
    }

    [Fact]
    public async Task ManagerDownloadRequiresBothValidSignatureAndExactDigest()
    {
        using var feed = new Feed();
        using var http = new HttpClient(feed);
        var client = new ReleaseClient(http, feed);
        var old = await feed.Check(null);
        await Assert.ThrowsAsync<InvalidDataException>(() => client.VerifyManagerAsync(old, null, default));
        feed.Files[ManagerExe] = "new Manager"u8.ToArray();
        feed.Files[ManagerBundle] = "manager signature"u8.ToArray();
        var release = await feed.Check(null);
        Assert.Equal(feed.Files[ManagerExe], await client.VerifyManagerAsync(release, null, default));
        await Assert.ThrowsAsync<InvalidDataException>(() => client.VerifyManagerAsync(release, [1], default));
        feed.RejectSignature = true;
        await Assert.ThrowsAsync<InvalidDataException>(() => client.VerifyManagerAsync(release, null, default));
        feed.RejectSignature = false;
        feed.Files[ManagerBundle] = [3];
        await Assert.ThrowsAsync<InvalidDataException>(() => client.VerifyManagerAsync(release, null, default));
    }

    [Fact]
    public void UpgradeOnlyManagerAndPreserveSite()
    {
        var temp = Directory.CreateTempSubdirectory("rms-upgrade-");
        try
        {
            var root = Path.Combine(temp.FullName, "RMS");
            var folder = Directory.CreateDirectory(Path.Combine(root, "Manager")).FullName;
            var exe = Path.Combine(folder, "RMS-Manager.exe");
            var script = Path.Combine(folder, "maintenance.ps1");
            var deployment = Path.Combine(Directory.CreateDirectory(Path.Combine(root,"scripts")).FullName, "deploy.ps1");
            File.WriteAllText(deployment, "pinned");
            File.WriteAllText(Path.Combine(root, ".env"), "RMS_VERSION=1.0.19");
            File.WriteAllText(Path.Combine(root, "docker-compose.yml"), "existing compose");
            File.WriteAllText(exe, "old Manager");
            File.WriteAllText(script, "old helper");
            var logs = Directory.CreateDirectory(Path.Combine(root + "-Logs", "Production"));
            var pending = Path.Combine(logs.FullName, "pending-release.json");
            File.WriteAllText(pending, "pending");
            Assert.Throws<InvalidDataException>(() => ManagerFiles.Replace(root, [1]));
            File.Delete(pending);
            if (OperatingSystem.IsWindows())
            {
                using var locked = File.Open(exe, FileMode.Open, FileAccess.Read, FileShare.Read);
                Assert.ThrowsAny<IOException>(() => ManagerFiles.Replace(root, [1]));
                Assert.Equal("old helper", File.ReadAllText(script));
            }
            ManagerFiles.Replace(root, [1]);
            Assert.Equal("old Manager", File.ReadAllText(exe + ".previous"));
            Assert.Equal("old helper", File.ReadAllText(script));
            Assert.Equal(new byte[]{1}, File.ReadAllBytes(exe));
            ManagerFiles.VerifyInstallation(exe);
            File.Delete(script);
            if (OperatingSystem.IsWindows())
            {
                using var locked = File.OpenRead(exe + ".sha256");
                Assert.ThrowsAny<IOException>(() => ManagerFiles.Replace(root, [9]));
                ManagerFiles.VerifyInstallation(exe);
                Assert.Equal(new byte[] { 1 }, File.ReadAllBytes(exe));
            }
            ManagerFiles.Replace(root, [3]);
            Assert.Equal(new byte[]{1}, File.ReadAllBytes(exe + ".previous"));
            File.Delete(exe);
            File.Delete(exe + ".sha256");
            ManagerFiles.Replace(root, [5]);
            ManagerFiles.VerifyInstallation(exe);
            Assert.False(File.Exists(script));
            Assert.Equal("pinned", File.ReadAllText(deployment));
            Assert.Equal("RMS_VERSION=1.0.19", File.ReadAllText(Path.Combine(root, ".env")));
            Assert.Equal("existing compose", File.ReadAllText(Path.Combine(root, "docker-compose.yml")));
        }
        finally { temp.Delete(true); }
    }

    [Fact]
    public async Task FreshSetupRequiresExactSignedKitAndManifest()
    {
        using var feed = new Feed();
        var release = await feed.Check(null);
        release.VerifySetupKit(feed.Files[Archive], feed.Files[Manifest]);
        Assert.Throws<InvalidDataException>(() => release.VerifySetupKit([1], feed.Files[Manifest]));
        Assert.Throws<InvalidDataException>(() => release.VerifySetupKit(feed.Files[Archive], [1]));
        feed.RejectSignature = true;
        var invalid = await feed.Check(null);
        Assert.Throws<InvalidDataException>(() => invalid.VerifySetupKit(feed.Files[Archive], feed.Files[Manifest]));
    }

    [Theory]
    [InlineData("cancel", UpdateOutcome.Cancelled)]
    [InlineData("success", UpdateOutcome.Installed)]
    [InlineData("rollback", UpdateOutcome.RolledBack)]
    [InlineData("failure", UpdateOutcome.Failed)]
    public async Task WindowsHandoffUsesOnlyTemporaryFixture(string mode, UpdateOutcome expected)
    {
        if (!OperatingSystem.IsWindows()) return;
        using var feed = new Feed();
        using var http = new HttpClient(feed);
        var client = new ReleaseClient(http, feed);
        var installed = new Version(1, 0, 9);
        var folder = Directory.CreateTempSubdirectory("Manager test ");
        try
        {
            var scripts = folder.CreateSubdirectory("scripts");
            File.WriteAllText(Path.Combine(folder.FullName, ".env"), "RMS_VERSION=1.0.9");
            File.WriteAllText(Path.Combine(scripts.FullName, "deploy.ps1"), """
                param($Environment,$Version,$ProductionReceipt,$ManagerFrom,$ManagerDigest)
                $ErrorActionPreference = 'Stop'
                if ($Environment -cne 'Production' -or $ManagerFrom -ne '1.0.9' -or $Version -ne '1.0.10' -or
                    (Get-FileHash -LiteralPath $ProductionReceipt).Hash -ne $ManagerDigest) { throw 'Invalid arguments' }
                $record = Get-Content -LiteralPath $ProductionReceipt -Raw | ConvertFrom-Json
                if ($record.version -ne $Version) { throw 'Wrong manifest' }
                Write-Host 'RMS:approval'
                switch ('MODE') {
                    'cancel' { Write-Host 'RMS:cancelled'; return }
                    'rollback' { Write-Host 'RMS:rolled-back'; exit 1 }
                    'success' { Set-Content -LiteralPath "$PSScriptRoot\..\.env" -Value "RMS_VERSION=$Version" -Encoding ascii }
                }
                Write-Host "Production deployment verified: $Version"
                if ('MODE' -eq 'failure') { exit 1 }
                """.Replace("MODE", mode));
            var deployer = new WindowsDeployer(new Progress<string>());
            var result = await new ProductionUpdate(client).RunAsync(folder.FullName, installed,
                await client.CheckAsync(installed), deployer.RunAsync);
            Assert.Equal(expected, result);
        }
        finally { folder.Delete(true); }
    }

    [Theory]
    [InlineData("signature")]
    [InlineData("replacement")]
    [InlineData("local")]
    [InlineData("offline")]
    [InlineData("current")]
    public async Task ChangedOrUntrustedReleaseNeverStartsDeployment(string change)
    {
        using var feed = new Feed();
        using var http = new HttpClient(feed);
        var client = new ReleaseClient(http, feed);
        var installed = new Version(change == "current" ? "1.0.10" : "1.0.9");
        var selected = await client.CheckAsync(installed);
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllText(Path.Combine(folder.FullName, ".env"),
                "RMS_VERSION=" + (change == "local" ? "1.0.8" : installed.ToString()));
            feed.RejectSignature = change == "signature";
            feed.Offline = change == "offline";
            if (change == "replacement")
            {
                feed.Files[Manifest] = [.. feed.Files[Manifest], 32];
                feed.UpdateHashes();
            }
            var result = await new ProductionUpdate(client).RunAsync(folder.FullName, installed, selected,
                (_, _, _, _, _) => throw new InvalidOperationException("Unexpected deployment"));
            Assert.Equal(UpdateOutcome.Changed, result);
        }
        finally { folder.Delete(true); }
    }

    [Theory]
    [InlineData(UpdateOutcome.Cancelled, false, UpdateOutcome.Cancelled)]
    [InlineData(UpdateOutcome.RolledBack, false, UpdateOutcome.RolledBack)]
    [InlineData(UpdateOutcome.Failed, false, UpdateOutcome.Failed)]
    [InlineData(UpdateOutcome.Installed, false, UpdateOutcome.Failed)]
    [InlineData(UpdateOutcome.Installed, true, UpdateOutcome.Installed)]
    public async Task DeploymentUsesExactManifestAndChecksSavedVersion(UpdateOutcome reported, bool save, UpdateOutcome expected)
    {
        using var feed = new Feed();
        using var http = new HttpClient(feed);
        var client = new ReleaseClient(http, feed);
        var installed = new Version(1, 0, 9);
        var selected = await client.CheckAsync(installed);
        var folder = Directory.CreateTempSubdirectory();
        var env = Path.Combine(folder.FullName, ".env");
        string? receipt = null;
        try
        {
            File.WriteAllText(env, "RMS_VERSION=1.0.9");
            var result = await new ProductionUpdate(client).RunAsync(folder.FullName, installed, selected,
                (root, from, to, path, digest) =>
                {
                    receipt = path;
                    Assert.Equal(folder.FullName, root);
                    Assert.Equal(installed, from);
                    Assert.Equal(selected.Latest, to);
                    Assert.Equal(feed.Files[Manifest], File.ReadAllBytes(path));
                    Assert.Equal(Hash(feed.Files[Manifest]), digest);
                    if (save) File.WriteAllText(env, $"RMS_VERSION={to}");
                    return Task.FromResult(reported);
                });
            Assert.Equal(expected, result);
            Assert.NotNull(receipt);
            Assert.False(File.Exists(receipt));
        }
        finally { folder.Delete(true); }
    }

    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    [Fact]
    public async Task RecoveryRequiresMatchingSignedOriginalKit()
    {
        using var feed = new Feed();
        using var http = new HttpClient(feed);
        var client = new ReleaseClient(http, feed);
        var version = new Version(1, 0, 10);
        Assert.Equal(feed.Files[Archive], await client.ReadOriginalKitAsync(version));
        Assert.EndsWith("/tags/v1.0.10", feed.Requests.First());
        await Assert.ThrowsAsync<InvalidDataException>(() => client.ReadOriginalKitAsync(new Version(1, 0, 11)));
        feed.RejectSignature = true;
        await Assert.ThrowsAsync<InvalidDataException>(() => client.ReadOriginalKitAsync(version));
    }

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
            byte[] data = url.StartsWith($"https://api.github.com/repos/{Repository}/releases/", StringComparison.Ordinal)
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
            var manager = Files.TryGetValue(ManagerExe, out var exe) && checksums.SequenceEqual(exe)
                && signature.SequenceEqual(Files[ManagerBundle]);
            if (RejectSignature || (!manager && (!signature.SequenceEqual(Files[SignatureName]) || !checksums.SequenceEqual(Files[Checksums]))))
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
