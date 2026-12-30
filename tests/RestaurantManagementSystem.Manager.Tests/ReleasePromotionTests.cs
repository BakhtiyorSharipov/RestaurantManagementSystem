using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using RestaurantManagementSystem.Manager.Core;
using RestaurantManagementSystem.Operations.Core;

namespace RestaurantManagementSystem.Operations.Tests;

// Offline tests for the release PR gate and the native restaurant kit. Replaces tests/promotion.ps1.
public sealed class ReleasePromotionTests : IDisposable
{
    private static readonly string Root = FindRoot();
    private readonly DirectoryInfo temp = Directory.CreateTempSubdirectory("rms-release-");
    private readonly ReleaseManifest sample =
        ReleaseManifest.Parse(File.ReadAllText(Path.Combine(Root, "tests", "fixtures", "restaurant-release.json")));
    private readonly string[] ids = ReleasePromotion.Migrations(Root);

    public void Dispose() => temp.Delete(true);

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "RestaurantManagementSystem.sln"))) return dir.FullName;
        throw new DirectoryNotFoundException();
    }

    private static JsonElement Element(object value) => JsonSerializer.SerializeToElement(value);

    private JsonElement Receipt(object? migrationsAfter = null) => Element(new
    {
        environment = "Staging", commit = sample.Commit, version = "1.0.9", backup = "private-path",
        references = new { api = sample.Api, client = sample.Client },
        migrationsAfter = migrationsAfter ?? string.Join("\r\n", ids)
    });

    private string Line() => ReleasePromotion.PromotionLine(Receipt(), "1.0.9", sample.Commit, ids);

    private JsonObject Pull(string? body = null) => new()
    {
        ["base"] = new JsonObject { ["ref"] = "production" },
        ["head"] = new JsonObject
        {
            ["ref"] = "master", ["sha"] = sample.Commit,
            ["repo"] = new JsonObject { ["full_name"] = ReleasePromotion.Repo }
        },
        ["body"] = body ?? Line()
    };

    private ReleaseManifest Promote(JsonObject pull, params string[] tags) =>
        ReleasePromotion.Manifest(Element(pull), ReleasePromotion.Repo, ids, tags);

    private static void Rejected(Action test, string expected) =>
        Assert.StartsWith(expected, Assert.Throws<InvalidDataException>(test).Message);

    [Fact]
    public void MigrationsAreReadFromTheCheckoutWithoutDesignerFiles()
    {
        Assert.NotEmpty(ids);
        Assert.All(ids, id => Assert.Matches(@"\A\d{14}_[A-Za-z0-9_]+\z", id));
        Assert.Equal(ids.Order(StringComparer.Ordinal), ids);
    }

    [Fact]
    public void StagingLineBecomesTheApprovedManifest()
    {
        var line = Line();
        Assert.Equal($"RMS-STAGING 1.0.9 {sample.Commit} {sample.Api.Split('@')[1]} {sample.Client.Split('@')[1]}", line);
        Assert.Equal(line, ReleasePromotion.PromotionLine(Receipt(ids), "1.0.9", sample.Commit, ids));
        var manifest = Promote(Pull(), "v1.0.8", "other");
        Assert.Equal(("1.0.9", sample.Commit, sample.Api, sample.Client), (manifest.Version, manifest.Commit, manifest.Api, manifest.Client));
        Assert.Equal(ids, manifest.Migrations);
        Assert.Contains("title=Release%20v1.0.9", ReleasePromotion.PullRequestUrl("1.0.9", line));
        Assert.Contains(Uri.EscapeDataString(line), ReleasePromotion.PullRequestUrl("1.0.9", line));
    }

    [Fact]
    public void ReceiptMustMatchCommitVersionAndMigrations()
    {
        Rejected(() => ReleasePromotion.PromotionLine(Receipt(), "1.0.9", sample.Commit, ["unknown"]), "Staging receipt");
        Rejected(() => ReleasePromotion.PromotionLine(Receipt(), "1.0.10", sample.Commit, ids), "Staging receipt");
        Rejected(() => ReleasePromotion.PromotionLine(Receipt(), "1.0.9", new string('c', 40), ids), "Staging receipt");
        Rejected(() => ReleasePromotion.PromotionLine(Receipt(""), "1.0.9", sample.Commit, ids), "Staging receipt");
        var noBackup = JsonNode.Parse(Receipt().GetRawText())!;
        noBackup["backup"] = "";
        Rejected(() => ReleasePromotion.PromotionLine(Element(noBackup), "1.0.9", sample.Commit, ids), "Staging receipt");
        var tag = JsonNode.Parse(Receipt().GetRawText())!;
        tag["references"]!["api"] = "ghcr.io/bakhtiyorsharipov/rms-api:1.0.9";
        Rejected(() => ReleasePromotion.PromotionLine(Element(tag), "1.0.9", sample.Commit, ids), "Invalid Staging api digest");
    }

    [Fact]
    public void OnlySameRepositoryMasterToProductionPullRequestsPromote()
    {
        var pull = Pull();
        pull["head"]!["ref"] = "feature";
        Rejected(() => Promote(pull), "Only a same");
        pull = Pull();
        pull["head"]!["repo"]!["full_name"] = "other/repository";
        Rejected(() => Promote(pull), "Only a same");
        pull = Pull();
        pull["base"]!["ref"] = "master";
        Rejected(() => Promote(pull), "Only a same");
        Rejected(() => ReleasePromotion.Manifest(Element(Pull()), "other/repository", ids, []), "Only a same");
        pull = Pull();
        pull["head"]!["sha"] = new string('c', 40);
        Rejected(() => Promote(pull), "Stale commit");
        var same = Line().Replace(sample.Client.Split('@')[1], sample.Api.Split('@')[1]);
        Rejected(() => Promote(Pull(same)), "Stale commit or repeated");
    }

    [Theory]
    [InlineData("")]
    [InlineData("twice")]
    [InlineData(" trailing")]
    [InlineData("01.0.9")]
    [InlineData("lowercase")]
    public void PullRequestNeedsExactlyOneExactLine(string variant)
    {
        var line = Line();
        var body = variant switch
        {
            "" => "",
            "twice" => line + "\n" + line,
            "01.0.9" => line.Replace("1.0.9", "01.0.9"),
            "lowercase" => "Notes\r\n" + line.Replace("RMS-STAGING", "rms-staging"),
            _ => line + variant
        };
        Rejected(() => Promote(Pull(body)), "Expected one");
        Assert.Equal("1.0.9", Promote(Pull("Tested on Staging.\r\n" + line + "\r\n")).Version);
    }

    [Theory]
    [InlineData("v1.0.9")]
    [InlineData("v1.0.10")]
    [InlineData("v2.0.0")]
    public void PublishedVersionsCannotBeRepeatedOrDowngraded(string tag) =>
        Rejected(() => Promote(Pull(), tag), "Release");

    [Fact]
    public void BaselineVersionIsAlwaysProtected()
    {
        var line = Line().Replace("1.0.9", "1.0.7");
        Rejected(() => Promote(Pull(line)), "Release 1.0.7 must be newer than v1.0.7");
    }

    [Fact]
    public void ImageMetadataMustComeFromThisRepositoryAndCommit()
    {
        object Image(string os = "linux", string source = "https://github.com/" + ReleasePromotion.Repo, string? commit = null) => new
        {
            os, architecture = "amd64",
            config = new { Labels = new Dictionary<string, string>
            {
                ["org.opencontainers.image.source"] = source,
                ["org.opencontainers.image.revision"] = commit ?? sample.Commit
            } }
        };
        ReleasePromotion.AssertImage(Element(Image()), "api", sample.Commit);
        ReleasePromotion.AssertImage(Element(new Dictionary<string, object> { ["linux/amd64"] = Image() }), "api", sample.Commit);
        Rejected(() => ReleasePromotion.AssertImage(Element(Image(os: "windows")), "api", sample.Commit), "Unexpected api");
        Rejected(() => ReleasePromotion.AssertImage(Element(Image(source: "https://github.com/other/fork")), "api", sample.Commit), "Unexpected api");
        Rejected(() => ReleasePromotion.AssertImage(Element(Image(commit: new string('c', 40))), "client", sample.Commit), "Unexpected client");
    }

    [Fact]
    public void RegistryDigestNeedsOneExactDigestLine()
    {
        var digest = "sha256:" + new string('a', 64);
        Assert.Equal(digest, ReleasePromotion.RegistryDigest($"Name: x\r\nMediaType: y\r\nDigest:    {digest}\r\n\r\nManifests:\n"));
        Rejected(() => ReleasePromotion.RegistryDigest("Name: x"), "Expected one");
        Rejected(() => ReleasePromotion.RegistryDigest($"Digest: {digest}\nDigest: {digest}"), "Expected one");
    }

    [Fact]
    public void ExportedKitIsNativeVerifiedAndAcceptedByInstalledManagers()
    {
        var manifest = Promote(Pull());
        var dir = Path.Combine(temp.FullName, "release");
        ProductionKit.Export(Root, dir, manifest);
        var release = File.ReadAllBytes(Path.Combine(dir, ProductionKit.Manifest));
        var archive = File.ReadAllBytes(Path.Combine(dir, ProductionKit.Archive));
        var sums = File.ReadAllBytes(Path.Combine(dir, ProductionKit.Checksums));

        var text = Encoding.UTF8.GetString(release);
        Assert.DoesNotContain("backup", text);
        Assert.DoesNotContain("previousImages", text);
        Assert.Equal(manifest, ReleaseManifest.Parse(text) with { Migrations = manifest.Migrations });
        Assert.Equal(manifest.Migrations, ReleaseManifest.Parse(text).Migrations);

        RestaurantSchedule.ValidateNativeKit(archive);
        using (var zip = new ZipArchive(new MemoryStream(archive)))
        {
            var names = zip.Entries.Select(e => e.FullName).ToArray();
            Assert.Equal(ProductionKit.Files(manifest).Order(), names.Order());
            Assert.DoesNotContain(names, n => n.EndsWith(".ps1") || n.EndsWith(".psm1") || n.Contains(".env") || n.Contains("fixture"));
            using var installer = zip.GetEntry("scripts/restaurant-release.json")!.Open();
            using var copy = new MemoryStream();
            installer.CopyTo(copy);
            Assert.Equal(release, copy.ToArray());
            using var compose = new StreamReader(zip.GetEntry("docker-compose.yml")!.Open());
            Assert.Equal(File.ReadAllText(Path.Combine(Root, "docker-compose.restaurant.yml")), compose.ReadToEnd());
        }

        var digests = new Dictionary<string, string>
        {
            [ReleasePolicy.Manifest] = Convert.ToHexStringLower(SHA256.HashData(release)),
            [ProductionKit.Archive] = Convert.ToHexStringLower(SHA256.HashData(archive))
        };
        Assert.Equal($"{digests[ReleasePolicy.Manifest]}  release.json\n{digests[ProductionKit.Archive]}  RMS-Windows.zip\n",
            Encoding.ASCII.GetString(sums));
        var validate = typeof(ReleasePolicy).GetMethod("Validate", BindingFlags.NonPublic | BindingFlags.Static)!;
        Assert.Equal(manifest.Commit, validate.Invoke(null, [release, sums, new Version(manifest.Version), digests]));

        Rejected(() => ProductionKit.Export(Root, dir, manifest), "Expected a new");
    }

    [Fact]
    public void ManifestFileRoundTripsAndRejectsTampering()
    {
        Assert.Equal(sample.Api, ReleaseManifest.Parse(sample.ToJson()).Api);
        var bad = JsonNode.Parse(sample.ToJson())!;
        bad["references"]!["client"] = "ghcr.io/other/rms-client@sha256:" + new string('a', 64);
        Rejected(() => ReleaseManifest.Parse(bad.ToJsonString()), "Invalid release manifest");
        bad = JsonNode.Parse(sample.ToJson())!;
        bad["migrations"] = new JsonArray("../outside");
        Rejected(() => ReleaseManifest.Parse(bad.ToJsonString()), "Invalid release manifest");
    }
}
