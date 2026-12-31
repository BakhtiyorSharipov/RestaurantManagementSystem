using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using RestaurantManagementSystem.Operations.Core;
using RestaurantManagementSystem.Operations.Tests;

namespace Rms.Staging;

// This constructor exists only in the linked test assembly. Never take a real deployment lock.
internal sealed partial class Stage
{
    internal Stage(StageLifecycleTests fixture, string version) : this(fixture.Root, version, fixture, fixture.Messages.Add)
    {
        Logs = fixture.Logs;
        Copies = fixture.Copies;
        gate = action => action(default);
        ready = url => url.Port == 8081;
        checkSpace = _ => { };
    }
}

public sealed class StageLifecycleTests : IDockerCommands, IDisposable
{
    internal readonly string Root = Directory.CreateTempSubdirectory("stage89-").FullName;
    internal string Logs => Path.Combine(Root, "logs");
    internal string Copies => Path.Combine(Root, "copies");
    internal readonly List<string> Messages = [];
    private readonly List<string[]> writes = [];
    private const string Schema = "20261212035528_InitialCreate";
    private const string Current = "1.0.26";
    private const string Next = "1.0.27";
    private static readonly string Old = "sha256:" + new string('a', 64);
    private static readonly string New = "sha256:" + new string('b', 64);
    private static readonly BuildInfo Build = new(new string('c', 40), "success", 7);
    private readonly Dictionary<string, string> hashes = [];
    private string running = Current;
    private bool wrongProject;
    private string? sandbox;
    private static readonly string SandboxId = new string('e', 64);
    private bool shared, expired, used;
    private static readonly string Oldest = "sha256:" + new string('d', 64);
    private static readonly string Stray = "sha256:" + new string('f', 64);
    private bool pulled;
    private readonly HashSet<string> removedTags = [];
    private static string Ghcr(string id) => "ghcr.io/bakhtiyorsharipov/rms-api@" + id;
    private bool failSwitch, changedSchema;
    private string Env => Path.Combine(Root, ".env.staging");
    private static Task<BuildInfo> Latest() => Task.FromResult(Build);

    public StageLifecycleTests()
    {
        foreach (var dir in new[] { Logs, Copies, Path.Combine(Root, "scripts"), Path.Combine(Root, ".git") })
            Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(Root, ".git", "HEAD"), "ref: refs/heads/master");
        File.WriteAllText(Env, "RMS_VERSION=" + Current + "\r\nOTHER=unchanged\r\n");
        var migrations = Directory.CreateDirectory(Path.Combine(Root, "src", "RestaurantManagementSystem.Infrastructure", "Migrations"));
        File.WriteAllText(Path.Combine(migrations.FullName, Schema + ".cs"), "");
        using var source = typeof(Stage).Assembly.GetManifestResourceStream("approved/docker-compose.staging.yml")!;
        using var file = File.Create(Path.Combine(Root, "docker-compose.staging.yml"));
        source.CopyTo(file);
        File.WriteAllText(Path.Combine(Logs, "release-" + Current + ".json"), JsonSerializer.Serialize(new
        {
            environment = "Staging",
            version = Current,
            previous = "1.0.25",
            commit = new string('a', 40),
            images = new { api = Old, client = Old },
            backup = Path.Combine(Copies, "2026-12-21_12-00-00-000")
        }));
    }

    public void Dispose() => Directory.Delete(Root, true);

    public string Run(string[] a, string? version = null, string? input = null)
    {
        Assert.DoesNotContain(a, s => s.Contains("restaurantmanagementsystem_", StringComparison.OrdinalIgnoreCase));
        switch (a[0])
        {
            case "context": return "npipe:////./pipe/dockerDesktopLinuxEngine";
            case "version": return "linux/amd64";
            case "volume" when a[1] == "ls": return "";
            case "volume" when a[1] == "create": return a[^1];
            case "volume" when a[1] == "inspect":
                return JsonSerializer.Serialize(new[]{new {Name=a[2],Driver="local",Labels=new {purpose="rms-recovery-test"},
                    Options=(string?)null,CreatedAt="2026-12-25"}});
            case "ps" when a[^1].StartsWith("ancestor="): return used ? SandboxId : "";
            case "ps" when a[^1] == "{{.Names}}": return sandbox == null ? "" : sandbox + "-db";
            case "ps": return sandbox == null ? "" : shared ? SandboxId + "\nother" : SandboxId;
            case "run":
                Assert.Contains("none", a);
                Assert.Contains("--pull=never", a);
                sandbox = a[Array.IndexOf(a, "--name") + 1][..^3];
                Assert.True(MaintenancePolicy.ValidSandbox(sandbox));
                return SandboxId;
            case "container" when a[1] == "inspect" && sandbox != null && a[2] == sandbox + "-db":
                return JsonSerializer.Serialize(new[]{new {
                    Id=SandboxId,Name="/"+sandbox+"-db",Config=new {Image="postgres:16-alpine",Labels=new {purpose="rms-recovery-test"}},
                    State=new {Running=true},HostConfig=new {NetworkMode="none"},Mounts=new[]{
                        new {Type="volume",Name=sandbox+"-data",Destination="/var/lib/postgresql/data"},
                        new {Type="volume",Name=sandbox+"-uploads",Destination="/restored"}}}});
            case "container" when a[1] == "rm":
                Assert.Equal(SandboxId, a[^1]);
                sandbox = null;
                break;
            case "volume" when a[1] == "rm": Assert.Null(sandbox); break;
            case "container" when a[1] == "inspect":
                var service = a[2] switch
                {
                    "rms-staging-api-1" => Service.Api,
                    "rms-staging-db-1" => Service.Database,
                    "rms-staging-client-1" => Service.Frontend,
                    _ => throw new InvalidOperationException()
                };
                var doc = JsonNode.Parse(OperationsCoreTests.Fixture(service, true).Replace(Current, running))!;
                if (wrongProject) doc[0]!["Config"]!["Labels"]!["com.docker.compose.project"] = "other";
                doc[0]!["Config"]!["Labels"]!["com.docker.compose.project.working_dir"] = Root;
                doc[0]!["Image"] = running == Current ? Old : New;
                return doc.ToJsonString();
            case "image" when a is ["image", "ls", "--no-trunc", "--format", _]:
                return pulled ? string.Join("\n", new[] { Old, New, Oldest, Stray }.Select(id => "ghcr.io/bakhtiyorsharipov/rms-api\t" + id)) : "";
            case "image" when a[1] == "ls": return expired && a[^1].EndsWith("1.0.25") && !removedTags.Contains(a[^1]) ? Oldest : "";
            case "image" when a is ["image", "inspect", "--format", "{{.Created}}", _]: return "2026-12-01T00:00:00Z";
            case "image" when a is ["image", "inspect", "--format", _, _] && a[3].StartsWith("{{json .RepoTags}}"):
                var plain = a[4] == Oldest ? new[] { "rms-api-staging:1.0.25", "rms-client-staging:1.0.25" }.Where(t => !removedTags.Contains(t))
                    : a[4] == Stray ? [] : new[] { "rms-api-staging:live" };
                var refs = removedTags.Contains(Ghcr(a[4])) ? [] : new[] { Ghcr(a[4]) };
                return JsonSerializer.Serialize(plain.Concat(refs)) + "|" + JsonSerializer.Serialize(refs);
            case "image" when a[1] == "rm":
                Assert.Contains("--no-prune", a);
                Assert.True(a[^1].EndsWith("-staging:1.0.25") || a[^1] == Ghcr(Oldest) || a[^1] == Ghcr(Stray), a[^1]);
                removedTags.Add(a[^1]);
                break;
            case "image" when a[^1].EndsWith("1.0.25"): return Oldest;
            case "image" when a.Length == 5: return a[^1].EndsWith(Current) ? Old : New;
            case "image" when a[1] == "inspect":
                return JsonSerializer.Serialize(new[]{new {Id=New,Os="linux",Architecture="amd64",Config=new {
                    Labels=new Dictionary<string,string>{{"org.opencontainers.image.revision",Build.Sha},
                        {"org.opencontainers.image.source","https://github.com/"+BuildInfo.Repo}}}}});
            case "buildx": return $"Digest: {New}\n Platform: linux/amd64";
            case "compose" when a[1] == "version": return "2.25.1";
            case "compose":
                Assert.Equal("rms-staging", a[2]);
                if (a[5] == "--project-directory")
                {
                    Assert.Equal(Env, a[4]);
                    Assert.Equal(Root, a[6]);
                    Assert.Equal(Path.Combine(Root, "isolated", "docker-compose.staging.yml"), a[8]);
                    a = [.. a.Take(5), .. a.Skip(7)];
                }
                if (a[7] == "config") return "";
                if (a[7] == "images") return "rms-staging-api-1 x\nrms-staging-client-1 x\nrms-staging-db-1 x";
                writes.Add(a);
                if (a[7] == "up")
                {
                    Assert.Contains("--no-deps", a);
                    Assert.DoesNotContain("db", a);
                    running = version!;
                    if (failSwitch && running == Next) throw new IOException();
                }
                return "";
            case "exec" when a[^1].StartsWith("SELECT tablename"): return "__EFMigrationsHistory\ncategories\nemployees\nexpense_categories\nexpenses\norder_items\norder_item_options\norder_number_counters\norders\npayments\nproduct_options\nproducts\nrestaurant_settings";
            case "exec" when a[^1].StartsWith("SELECT count"): return "1";
            case "exec" when a[^1].StartsWith("SELECT"):
                return changedSchema && writes.Any(x => x.Contains("/app/efbundle")) ? Schema + "\nextra" : Schema;
            case "exec" when a[2] == "sha256sum": return hashes[a[3]] + "  file";
            case "cp" when a[2].StartsWith(SandboxId + ":/backup/"):
                hashes[a[2].Split(':')[1]] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(a[1])));
                break;
            case "cp":
                Assert.StartsWith(Copies, a[2]);
                if (a[2].EndsWith(".gz"))
                {
                    using var stream = File.Create(a[2]);
                    using var gzip = new GZipStream(stream, CompressionLevel.Fastest);
                    using var tar = new TarWriter(gzip);
                    tar.WriteEntry(new PaxTarEntry(TarEntryType.Directory, "./"));
                }
                else File.WriteAllText(a[2], "dump");
                hashes[a[1].Split(':')[1]] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(a[2])));
                break;
            case "create":
                Assert.Contains("type=volume,source=rms-staging_staging_restaurant_uploads,target=/files,readonly", a);
                writes.Add(a);
                return new string('d', 64);
            case "exec": case "pull": case "tag": case "start": case "rm": break;
            default: throw new InvalidOperationException(a[0]);
        }
        writes.Add(a);
        return "";
    }

    [Fact]
    public async Task IsolatedDeploymentLeavesFeatureBranchAndDatabaseProjectInPlace()
    {
        var source = Directory.CreateDirectory(Path.Combine(Root, "isolated")).FullName;
        foreach (var name in new[] { ".git", "scripts", "src" })
            Directory.Move(Path.Combine(Root, name), Path.Combine(source, name));
        File.Move(Path.Combine(Root, "docker-compose.staging.yml"), Path.Combine(source, "docker-compose.staging.yml"));
        Directory.CreateDirectory(Path.Combine(Root, ".git"));
        var head = Path.Combine(Root, ".git", "HEAD");
        File.WriteAllText(head, "ref: refs/heads/feature");
        var stage = new Stage(this, Current) { Source = source };
        var token = await stage.ReleaseAsync(null, Build, null, Latest);
        await stage.ReleaseAsync(null, Build, token, Latest);
        Assert.Equal("ref: refs/heads/feature", File.ReadAllText(head));
        Assert.Contains("RMS_VERSION=" + Next, File.ReadAllText(Env));
        Assert.False(File.Exists(Path.Combine(source, ".env.staging")));
        Assert.Equal(Build.Sha, Records.Read(Next, Logs).Commit);
    }

    private async Task Deploy()
    {
        var stage = new Stage(this, Current);
        var token = await stage.ReleaseAsync(null, Build, null, Latest);
        Assert.Empty(writes);
        await stage.ReleaseAsync(null, Build, token, Latest);
    }

    [Fact]
    public async Task PromotionLineProvesTheRunningReleaseAndChangesNothing()
    {
        await Deploy();
        var count = writes.Count;
        var stage = new Stage(this, Next);
        var line = stage.PromotionLine(Build, Root, Build.Sha);
        Assert.Equal($"RMS-STAGING {Next} {Build.Sha} {New} {New}", line);
        Assert.Equal(count, writes.Count);
        Assert.Throws<InvalidDataException>(() => stage.PromotionLine(Build with { Sha = new string('f', 40) }, Root, Build.Sha));
        Assert.Throws<InvalidDataException>(() => stage.PromotionLine(Build with { Status = "failure" }, Root, Build.Sha));
        Assert.Throws<InvalidDataException>(() => stage.PromotionLine(Build, Root, new string('f', 40)));
        running = Current;
        Assert.ThrowsAny<Exception>(() => stage.PromotionLine(Build, Root, Build.Sha));
        running = Next;
        File.WriteAllText(Path.Combine(Logs, "pending.json"), "{}");
        Assert.Throws<InvalidDataException>(() => stage.PromotionLine(Build, Root, Build.Sha));
        File.Delete(Path.Combine(Logs, "pending.json"));
        Assert.Equal(line, stage.PromotionLine(Build, Root, Build.Sha));
    }

    [Fact]
    public async Task DeployThenRollbackPreservesSettingsAndUsesOneMigration()
    {
        await Deploy();
        var deployed = Records.Read(Next, Logs);
        Assert.Equal(Current, deployed.Previous);
        Assert.False(deployed.Blocks(Build));
        var warning = deployed.RollbackWarning(Next, Current);
        Assert.Contains($"from {Next} to {Current}", warning);
        Assert.Contains(Build.Sha[..8], warning);
        Assert.Contains("automatic deployment", warning);
        Assert.Contains("different commit", warning);
        var rollback = new Stage(this, Next);
        var token = await rollback.ReleaseAsync(Current, null, null, Latest);
        await rollback.ReleaseAsync(Current, null, token, Latest);
        Assert.Equal("RMS_VERSION=" + Current + "\r\nOTHER=unchanged\r\n", File.ReadAllText(Env));
        Assert.Single(writes, x => x.Contains("/app/efbundle"));
        Assert.Equal(2, Directory.GetDirectories(Copies).Length);
        Assert.False(File.Exists(Path.Combine(Logs, "pending.json")));
        var reverted = Records.Read(Current, Logs);
        Assert.True(reverted.Blocks(Build));
        Assert.True(reverted.Blocks(Build with { Run = 99 }));
        Assert.False(reverted.Blocks(Build with { Sha = new string('f', 40) }));
        Assert.False(reverted.Blocks(null));
        await Assert.ThrowsAsync<InvalidDataException>(() => new Stage(this, Current).ReleaseAsync(null, Build, null, Latest));
        File.Move(Path.Combine(Logs, $"release-{Next}.json"), Path.Combine(Logs, "unpaired.json"));
        Assert.False(Records.Read(Current, Logs).Blocks(Build));
    }

    [Fact]
    public async Task FailedSwitchRestoresPreviousPairAndKeepsEvidence()
    {
        failSwitch = true;
        await Assert.ThrowsAsync<IOException>(Deploy);
        Assert.Equal(Current, running);
        Assert.True(File.Exists(Path.Combine(Logs, "pending.json")));
        Assert.Single(Directory.GetDirectories(Copies));
    }

    [Fact]
    public async Task UnexpectedMigrationNeverSwitchesApps()
    {
        changedSchema = true;
        await Assert.ThrowsAsync<InvalidDataException>(Deploy);
        Assert.DoesNotContain(writes, x => x.Contains("up"));
        Assert.True(File.Exists(Path.Combine(Logs, "pending.json")));
    }

    [Fact]
    public async Task ChangedConfigurationInvalidatesPreviewBeforePull()
    {
        var stage = new Stage(this, Current);
        var token = await stage.ReleaseAsync(null, Build, null, Latest);
        File.AppendAllText(Env, "OTHER2=value\n");
        await Assert.ThrowsAsync<InvalidDataException>(() => stage.ReleaseAsync(null, Build, token, Latest));
        Assert.Empty(writes);
    }

    [Fact]
    public async Task BackupThenChangedArchiveBlocksRestore()
    {
        var stage = new Stage(this, Current);
        await stage.Maintain(Care.Backup, null, null, false, null);
        Assert.Empty(writes);
        await stage.Maintain(Care.Backup, null, null, false, Messages.Last()[7..]);
        var folder = Assert.Single(Directory.GetDirectories(Copies));
        var id = Path.GetFileName(folder);
        await stage.Maintain(Care.Verify, id, null, true, null);
        File.AppendAllText(Path.Combine(folder, "database.dump"), "changed");
        await Assert.ThrowsAsync<InvalidDataException>(() => stage.Maintain(Care.Verify, id, null, true, Messages.Last()[7..]));
        File.WriteAllText(Path.Combine(folder, "extra"), "unexpected");
        Assert.Throws<InvalidDataException>(() => Stage.VerifyFolder(folder));
    }

    private async Task<string> Manual(Stage stage)
    {
        await stage.Maintain(Care.Backup, null, null, false, null);
        await stage.Maintain(Care.Backup, null, null, false, Messages.Last()[7..]);
        return Directory.GetDirectories(Copies).Order().Last();
    }

    [Fact]
    public async Task WrongProjectBlocksManualBackupBeforeWrites()
    {
        wrongProject = true;
        await Assert.ThrowsAsync<OperationFailure>(() => new Stage(this, Current).Maintain(Care.Backup, null, null, false, null));
        Assert.Empty(writes);
        Assert.Empty(Directory.GetDirectories(Copies));
    }

    [Fact]
    public async Task SuccessfulDisposableRestoreRemovesOnlyItsOwnResources()
    {
        var stage = new Stage(this, Current);
        var folder = await Manual(stage);
        var id = Path.GetFileName(folder);
        await stage.Maintain(Care.Verify, id, null, false, null);
        await stage.Maintain(Care.Verify, id, null, false, Messages.Last()[7..]);
        Assert.Null(sandbox);
        Assert.Single(writes, a => a[0] == "container" && a[1] == "rm");
        Assert.Single(writes, a => a[0] == "volume" && a[1] == "rm");
        Assert.Equal(folder, Assert.Single(Directory.GetDirectories(Copies)));
    }

    [Fact]
    public async Task SandboxRequiresSoleOwnershipAndMatchingArchives()
    {
        var stage = new Stage(this, Current);
        var id = Path.GetFileName(await Manual(stage));
        await stage.Maintain(Care.Verify, id, null, true, null);
        await stage.Maintain(Care.Verify, id, null, true, Messages.Last()[7..]);
        Assert.NotNull(sandbox);
        await stage.Maintain(Care.Sandboxes, id, null, false, null);
        Assert.Equal("Match " + sandbox, Messages.Last());
        await stage.Maintain(Care.RemoveSandbox, id, sandbox, false, null);
        var approval = Messages.Last()[7..];
        shared = true;
        await Assert.ThrowsAsync<InvalidDataException>(() => stage.Maintain(Care.RemoveSandbox, id, sandbox, false, approval));
        Assert.NotNull(sandbox);
        shared = false;
        var hash = hashes["/backup/database.dump"];
        hashes["/backup/database.dump"] = "wrong";
        await Assert.ThrowsAsync<InvalidDataException>(() => stage.Maintain(Care.RemoveSandbox, id, sandbox, false, approval));
        hashes["/backup/database.dump"] = hash;
        await stage.Maintain(Care.RemoveSandbox, id, sandbox, false, approval);
        Assert.Null(sandbox);
        Assert.Single(Directory.GetDirectories(Copies));
    }

    [Fact]
    public async Task RetentionRechecksUseAndPreservesManualAndRollbackCopies()
    {
        var stage = new Stage(this, Current);
        var manual = await Manual(stage);
        var oldest = await Manual(stage);
        File.WriteAllText(Path.Combine(Logs, "release-1.0.25.json"), JsonSerializer.Serialize(new
        {
            environment = "Staging",
            version = "1.0.25",
            previous = "1.0.24",
            commit = new string('e', 40),
            images = new { api = Oldest, client = Oldest },
            backup = oldest
        }));
        var prior = await Manual(stage);
        Directory.Move(prior, Path.Combine(Copies, "2026-12-21_12-00-00-000"));
        writes.Clear();
        await Deploy();
        stage = new Stage(this, Next);
        expired = true;
        await stage.Maintain(Care.Images, null, null, false, null);
        var token = Messages.Last()[7..];
        used = true;
        await Assert.ThrowsAsync<InvalidDataException>(() => stage.Maintain(Care.Images, null, null, false, token));
        used = false;
        await stage.Maintain(Care.Images, null, null, false, token);
        // Both expired tags, then the pulled copy that kept the image on disk.
        Assert.Equal(["rms-api-staging:1.0.25", "rms-client-staging:1.0.25", Ghcr(Oldest)],
            writes.Where(a => a[0] == "image" && a[1] == "rm").Select(a => a[^1]));
        await stage.Maintain(Care.Backups, null, null, false, null);
        Assert.Equal("Plan " + Path.GetFileName(oldest), Messages[^2]);
        var approval = Messages.Last()[7..];
        File.AppendAllText(Path.Combine(oldest, "database.dump"), "changed");
        await Assert.ThrowsAsync<InvalidDataException>(() => stage.Maintain(Care.Backups, null, null, false, approval));
        Assert.True(Directory.Exists(oldest));
        await stage.Maintain(Care.Backups, null, null, false, null);
        await stage.Maintain(Care.Backups, null, null, false, Messages.Last()[7..]);
        Assert.False(Directory.Exists(oldest));
        Assert.True(Directory.Exists(manual));
        Assert.Equal(3, Directory.GetDirectories(Copies).Length);
    }

    // An expired tag's pulled copy and an untagged leftover are removed. Live, previous and tagged images stay.
    [Fact]
    public async Task RetentionAlsoFreesPulledCopiesOfExpiredImages()
    {
        File.WriteAllText(Path.Combine(Logs, "release-1.0.25.json"), JsonSerializer.Serialize(new
        {
            environment = "Staging", version = "1.0.25", previous = "1.0.24", commit = new string('e', 40),
            images = new { api = Oldest, client = Oldest }, backup = Path.Combine(Copies, "2026-12-20_12-00-00-000")
        }));
        await Deploy();
        var stage = new Stage(this, Next);
        expired = pulled = true;
        await stage.Maintain(Care.Images, null, null, false, null);
        Assert.Contains("Plan unused pulled image " + Stray[7..19], Messages);
        await stage.Maintain(Care.Images, null, null, false, Messages.Last()[7..]);
        var removed = writes.Where(a => a[0] == "image" && a[1] == "rm").Select(a => a[^1]).ToArray();
        Assert.Equal(["rms-api-staging:1.0.25", "rms-client-staging:1.0.25", Ghcr(Oldest), Ghcr(Stray)], removed);
    }

    [Fact]
    public void FailureLineKeepsDockerReasonWithoutSecrets()
    {
        Assert.Equal("Native Staging operation failed: Docker pull failed: net/http: TLS handshake timeout",
            OperationsPolicy.FailureLine(new IOException("Docker pull failed: net/http: TLS handshake timeout")));
        Assert.DoesNotContain("abc123", OperationsPolicy.FailureLine(new IOException("Docker login failed: token=abc123")));
        Assert.Equal("Native Staging operation failed: NullReferenceException", OperationsPolicy.FailureLine(new NullReferenceException("x")));
        Assert.Equal("Native Staging operation failed: Docker pull failed: Get \"https://ghcr.io/v2/\": EOF",
            OperationsPolicy.Progress("Native Staging operation failed: Docker pull failed: Get \"https://ghcr.io/v2/\": EOF"));
        Assert.Equal("Native Staging operation failed.", OperationsPolicy.Progress("Native Staging operation failed: secret=1"));
    }

    [Fact]
    public void RejectAmbiguousManifestAndUnsafePaths()
    {
        Assert.Throws<InvalidDataException>(() => Stage.Pinned("api", $"Digest: {New}\nDigest: {New}\nPlatform: linux/amd64"));
        Assert.Throws<InvalidDataException>(() => Stage.Pinned("api", $"Digest: {New}\nPlatform: linux/arm64"));
        Assert.Throws<InvalidDataException>(() => new Stage(this, Current).BackupPath(Path.Combine(Root, "2026-12-21_12-00-00-000")));
        Assert.Throws<InvalidDataException>(() => Stage.ChangeVersion("RMS_VERSION=1.0.26\nRMS_VERSION=1.0.26", Current, Next));
    }
}
