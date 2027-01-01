using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using RestaurantManagementSystem.Manager.Core;
using RestaurantManagementSystem.Operations.Core;

namespace RestaurantManagementSystem.Manager.Tests;

public sealed class KitMaintenanceTests : IDisposable
{
    private readonly DirectoryInfo temp = Directory.CreateTempSubdirectory();
    public void Dispose() => temp.Delete(true);
    private string Root => Path.Combine(temp.FullName, "RMS");
    private ProductionRecords Records => new(Root);
    private const string Old = "1.0.1", Next = "1.0.2", Initial = "20260101000000_Test";
    private const string Project = "restaurantmanagementsystem";
    private static readonly string Commit = new('a', 40);
    private static readonly string Db = new('d', 64), Api = new('a', 64), Client = new('c', 64);
    private static string Reference(string key) => $"ghcr.io/bakhtiyorsharipov/rms-{key}@sha256:{new string('9', 64)}";
    private static ReleasePlan Plan(string version) => new(version, Commit,
        new() { ["api"] = Reference("api"), ["client"] = Reference("client") }, Initial);
    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    private static byte[] Archive(string name = "./images/test.jpg", TarEntryType type = TarEntryType.RegularFile)
    {
        using var buffer = new MemoryStream();
        using (var gzip = new GZipStream(buffer, CompressionMode.Compress, true))
        using (var writer = new TarWriter(gzip))
        {
            var entry = new PaxTarEntry(type, name);
            if (type == TarEntryType.RegularFile) entry.DataStream = new MemoryStream([7, 8]);
            else entry.LinkName = "/tmp/unsafe";
            writer.WriteEntry(entry);
        }
        return buffer.ToArray();
    }

    private sealed class Fake(string root) : IDockerCommands
    {
        public readonly List<string> Calls = [];
        public string Schema = Initial, Active = Old;
        public bool FailSwitch, FailMigration, Foreign, Missing, BadHash, CrashAfterMigration;
        public string? Owner, MigrateTo;
        public bool SharedNetwork, InUse, MissingPrior, OwnerReset = true;
        public readonly HashSet<string> Pulled = [], Removed = [];
        public static string Ghcr(string id) => "ghcr.io/bakhtiyorsharipov/rms-api@" + id;
        private byte[] uploads = Archive();
        private readonly Dictionary<string, string> tags = [];
        private static string Image(string key) => "sha256:" + new string(key.EndsWith(Old) ? '1' : key.EndsWith("1.0.0") ? '0' : key.EndsWith("1.0.3") ? '3' : '2', 64);

        public string Run(string[] args, string? version = null, string? input = null)
        {
            var cmd = string.Join(' ', args);
            Calls.Add(cmd);
            if (args[0] == "context") return "npipe:////./pipe/dockerDesktopLinuxEngine";
            if (args[0] == "version") return "linux/amd64";
            if (cmd == "compose version --short") return "5.8.1";
            if (args[0] == "compose")
            {
                Assert.Contains(Path.Combine(root, ".env"), args);
                if (cmd.EndsWith("config --format json"))
                {
                    object Service(string key, string source, string target) => new
                    {
                        image = key == "db" ? "postgres:16-alpine" : $"rms-api:{version}",
                        volumes = new[] { new { type = "volume", source, target } }
                    };
                    return JsonSerializer.Serialize(new
                    {
                        name = Project,
                        services = new
                        {
                            db = Service("db", "db", "/var/lib/postgresql/data"),
                            api = Service("api", "uploads", "/app/wwwroot/uploads"),
                            client = new { image = $"rms-client:{version}", ports = new[] { new { published = "8080" } } }
                        },
                        volumes = new { db = new { name = Project + "_postgres_data" }, uploads = new { name = Project + "_restaurant_uploads" } }
                    });
                }
                if (cmd.EndsWith(" images")) return "rms-db postgres\nrms-api image\nrms-client image";
                if (cmd.Contains("efbundle") && FailMigration) throw new IOException();
                if (cmd.Contains("efbundle") && MigrateTo != null)
                {
                    Schema = MigrateTo;
                    if (CrashAfterMigration) throw new IOException();
                }
                if (cmd.EndsWith("--seed-owner")) Owner = input;
                if (cmd.EndsWith("--reset-owner")) Owner = "reset:" + input;
                if (args.Contains("up") && !cmd.EndsWith(" db"))
                {
                    Active = version!;
                    if (FailSwitch && version == Next) throw new IOException();
                }
                return "";
            }
            if (args[0] == "inspect")
            {
                var key = args[^1][4..];
                var db = key == "db";
                var tag = $"rms-{key}:{Active}";
                var labels = new Dictionary<string, string>
                {
                    ["com.docker.compose.project"] = Foreign ? "foreign" : Project,
                    ["com.docker.compose.service"] = key,
                    ["com.docker.compose.project.working_dir"] = root
                };
                return JsonSerializer.Serialize(new[] { new
                {
                    Id = db ? Db : key == "api" ? Api : Client, Name = "/rms-" + key,
                    Config = new { Image = db ? "postgres:16-alpine" : tag, Labels = labels },
                    Image = tags.GetValueOrDefault(tag,Image(tag)),
                    Mounts = new[] { new { Type = "volume", Name = Project + (db ? "_postgres_data" : "_restaurant_uploads"),
                        Destination = db ? "/var/lib/postgresql/data" : "/app/wwwroot/uploads" } },
                    State = new { Running = true, Status = "running", Health = new { Status = "healthy" } }
                }});
            }
            if (args[0] == "buildx" || args is ["image", "inspect", _])
            {
                var labels = new Dictionary<string, string>
                {
                    ["org.opencontainers.image.source"] = "https://github.com/BakhtiyorSharipov/RestaurantManagementSystem",
                    ["org.opencontainers.image.revision"] = Commit
                };
                var data = JsonSerializer.Serialize(new
                {
                    Os = "linux",
                    Architecture = "amd64",
                    Config = new { Labels = labels },
                    RepoDigests = new[] { args[^1] }
                });
                return args[0] == "buildx" ? data : "[" + data + "]";
            }
            if (args is ["network", "inspect", _])
                return JsonSerializer.Serialize(new[] { new { Name = Project + "_default", Id = new string('e',64),
                    Labels = new Dictionary<string,string> { ["com.docker.compose.project"] = Project },
                    Containers = new[] { Db, Api, SharedNetwork ? "other" : Client }.ToDictionary(x => x,x => new { }) } });
            if (args is ["volume", "inspect", var name])
                return JsonSerializer.Serialize(new[] { new { Name = name, Driver = "local", Labels = new Dictionary<string,string>
                {
                    ["com.docker.compose.project"] = Project, ["com.docker.compose.volume"] = name[(Project.Length + 1)..]
                }}});
            if (args is ["image", "ls", "--no-trunc", "-q", var tagName])
                return MissingPrior && tagName.EndsWith(Old) ? "" : Image(tagName);
            if (args is ["ps", "-aq", "--filter", _]) return InUse ? Api : "";
            if (args is ["image", "ls", "--format", _]) return string.Join('\n', tags.Keys);
            if (args is ["ps", "-aq", "--no-trunc", "--filter", var filter]) return filter.EndsWith("postgres_data") ? Db : Api;
            if (args[0] == "tag") tags[args[2]] = Image(args[1]);
            if (args is ["image", "inspect", "--format", var label, _] && label.Contains(Lifecycle.OwnerResetLabel))
                return OwnerReset ? "1" : "<no value>";
            if (args is ["image", "inspect", "--format", var format, var target] && format.StartsWith("{{json .RepoTags}}"))
            {
                // The expired 1.0.0 image keeps plain tags until both are removed. Stray images only have a pulled copy.
                var plain = target.EndsWith(new string('0', 64))
                    ? new[] { "rms-api:1.0.0", "rms-client:1.0.0" }.Where(t => !Removed.Contains(t)).ToArray()
                    : Pulled.Contains(target) ? [] : ["rms-api:live"];
                string[] refs = Pulled.Contains(target) && !Removed.Contains(Ghcr(target)) ? [Ghcr(target)] : [];
                return JsonSerializer.Serialize(plain.Concat(refs)) + "|" + JsonSerializer.Serialize(refs);
            }
            if (args is ["image", "inspect", "--format", "{{.Created}}", var built])
                return built.EndsWith(new string('9', 64)) ? DateTimeOffset.UtcNow.ToString("O") : "2026-12-01T00:00:00Z";
            if (args is ["image", "ls", "--no-trunc", "--format", _])
                return string.Join('\n', Pulled.Select(id => "ghcr.io/bakhtiyorsharipov/rms-api\t" + id));
            if (args is ["image", "rm", "--no-prune", var reference]) Removed.Add(reference);
            if (args is ["image", "inspect", "--format", ..]) return tags.GetValueOrDefault(args[^1], Image(args[^1]));
            if (args[0] == "create") return new string('f', 64);
            if (args[0] == "cp" && args[2].EndsWith(":/tmp/uploads.tgz")) uploads = File.ReadAllBytes(args[1]);
            if (args[0] == "cp" && args[1].Contains(":/tmp/") && !args[1].Contains(root))
                File.WriteAllBytes(args[2], args[1].EndsWith(".dump") ? [1, 2] : uploads);
            if (args.Contains("sha256sum"))
                return BadHash ? "bad" : Hash(args[^1].EndsWith(".dump") ? [1, 2] : args[^1].EndsWith(".tgz") ? uploads : [7, 8]);
            if (cmd.Contains("__EFMigrationsHistory")) return Schema;
            if (cmd.Contains("pg_tables")) return "categories\nemployees\nexpense_categories\nexpenses\norder_items\norder_item_options\norder_number_counters\norders\npayments\nproduct_options\nproducts\nrestaurant_settings";
            if (cmd.Contains("SELECT 1")) return "1";
            if (args[0] == "ps" && Missing) return "rms-db";
            return "";
        }
    }

    private Lifecycle Ops(Fake fake, Action<string>? space = null) =>
        new(Root, Root, fake, _ => { }) { Probe = _ => { }, Space = space ?? (_ => { }) };
    private void Create()
    {
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(Records.Logs);
        Directory.CreateDirectory(Records.Backups);
        File.WriteAllText(Path.Combine(Root, "docker-compose.yml"), "fixture");
    }
    private Fake Existing()
    {
        Create();
        File.WriteAllText(Path.Combine(Root, ".env"), "RMS_VERSION=" + Old + "\r\nPOSTGRES_DB=restaurant\r\n");
        return new(Root);
    }

    [Fact]
    public void SetupChecksAreReadOnlyAndSeedUsesStdin()
    {
        var fake = new Fake(Root);
        var ops = Ops(fake);
        ops.InstallCore(Plan(Next), null, null, null, false, () => { }, Create);
        Assert.False(Directory.Exists(Root));
        Assert.DoesNotContain(fake.Calls, x => x.StartsWith("pull"));
        const string password = "Test-password-123";
        ops.InstallCore(Plan(Next), password, null, null, true, () => { }, Create);
        Assert.Equal(password, fake.Owner);
        Assert.DoesNotContain(fake.Calls, x => x.Contains(password));
        Assert.DoesNotContain(password, File.ReadAllText(Path.Combine(Root, ".env")));
        Assert.Equal("Nightly", Assert.Single(Records.History()).Kind);
    }

    [Fact]
    public void RestoreUsesVerifiedSourceWithoutSeeding()
    {
        var fake = Existing();
        var item = Ops(fake).Backup(Old, "Manual");
        var source = BackupStore.Copy(item, temp.FullName);
        Directory.Move(Root, Root + "-old");
        var server = new Fake(Root);
        Ops(server).InstallCore(Plan(Next), null, source.Folder, source.Hash, true, () => { }, Create);
        Assert.Null(server.Owner);
        Assert.Contains(server.Calls, c => c.Contains("pg_restore --exit-on-error --single-transaction"));
        Assert.Contains(server.Calls, c => c.Contains("sha256sum /files/"));
    }

    [Fact]
    public void OccupiedServerIsNeverOverwritten()
    {
        var fake = new Fake(Root) { Missing = true };
        Assert.Throws<InvalidDataException>(() => Ops(fake).InstallCore(Plan(Next), "Test-password-123", null, null, true, () => { }, Create));
        Assert.False(Directory.Exists(Root));
    }

    [Theory]
    [InlineData(false, false, 2)]
    [InlineData(true, false, 0)]
    [InlineData(false, true, 0)]
    public void ScheduledRetentionOnlyRemovesRecordedUnusedOlderTags(bool busy, bool missingPrior, int count)
    {
        var fake = Existing();
        var ops = Ops(fake);
        Assert.True(ops.Deploy(Old, Next, Plan(Next)));
        fake.InUse = busy;
        fake.MissingPrior = missingPrior;
        var id = "sha256:" + new string('0', 64);
        var receipt = Path.Combine(Records.Logs, "release-1.0.0.json");
        File.WriteAllText(receipt, JsonSerializer.Serialize(new
        {
            version = "1.0.0", environment = "Production", images = new { api = id, client = id }
        }));
        fake.Calls.Clear();
        ops.RetainImages(Next);
        var removals = fake.Calls.Where(x => x.StartsWith("image rm")).ToArray();
        Assert.Equal(count, removals.Length);
        Assert.All(removals, x => Assert.Matches(@"^image rm --no-prune rms-(api|client):1\.0\.0$", x));
        Assert.DoesNotContain(fake.Calls, x => x.Contains("staging") || x.Contains("prune -"));
    }

    // A newer release that was rolled back is never a rollback target, so its images expire too.
    [Theory]
    [InlineData(true, 2)]
    [InlineData(false, 0)]
    public void RetentionRemovesRolledBackNewerReleaseOnlyWithItsRollbackReceipt(bool rolledBack, int count)
    {
        var fake = Existing();
        var ops = Ops(fake);
        Assert.True(ops.Deploy(Old, Next, Plan(Next)));
        var id = "sha256:" + new string('3', 64);
        File.WriteAllText(Path.Combine(Records.Logs, "release-1.0.3.json"), JsonSerializer.Serialize(new
        {
            version = "1.0.3", environment = "Production", images = new { api = id, client = id }
        }));
        if (rolledBack) File.WriteAllText(Path.Combine(Records.Logs, "rollback-1.0.3.json"), "{}");
        fake.Calls.Clear();
        ops.RetainImages(Next);
        var removals = fake.Calls.Where(x => x.StartsWith("image rm")).ToArray();
        Assert.Equal(count, removals.Length);
        Assert.All(removals, x => Assert.Matches(@"^image rm --no-prune rms-(api|client):1\.0\.3$", x));
    }

    // The Agent sweep removes the expired image's pulled copy and an old untagged leftover,
    // but keeps a recent build that a deployment may still tag, and anything a container uses.
    [Theory]
    [InlineData(true, false, 4)]
    [InlineData(false, false, 3)]
    [InlineData(true, true, 0)]
    public void RetentionFreesPulledCopies(bool sweep, bool busy, int count)
    {
        var fake = Existing();
        var ops = Ops(fake);
        Assert.True(ops.Deploy(Old, Next, Plan(Next)));
        var expired = "sha256:" + new string('0', 64);
        var stray = "sha256:" + new string('8', 64);
        var recent = "sha256:" + new string('9', 64);
        File.WriteAllText(Path.Combine(Records.Logs, "release-1.0.0.json"), JsonSerializer.Serialize(new
        {
            version = "1.0.0", environment = "Production", images = new { api = expired, client = expired }
        }));
        fake.Pulled.UnionWith([expired, stray, recent]);
        fake.InUse = busy;
        fake.Calls.Clear();
        ops.RetainImages(Next, sweep);
        var removals = fake.Calls.Where(x => x.StartsWith("image rm")).Select(x => x.Split(' ')[^1]).ToArray();
        Assert.Equal(count, removals.Length);
        if (busy) return;
        Assert.Equal(["rms-api:1.0.0", "rms-client:1.0.0", Fake.Ghcr(expired)], removals.Take(3));
        Assert.Equal(sweep, removals.Contains(Fake.Ghcr(stray)));
        Assert.DoesNotContain(Fake.Ghcr(recent), removals);
    }

    [Theory]
    [InlineData("Error response from daemon: Get \"https://ghcr.io/v2/\": net/http: TLS handshake timeout\n",
        "Error response from daemon: Get \"https://ghcr.io/v2/\": net/http: TLS handshake timeout")]
    [InlineData("pulling\nlogin failed: token=abc123 rejected", "login failed: token=[redacted] rejected")]
    [InlineData("", "")]
    [InlineData("invalid POSTGRES_PASSWORD=abc JWT_SECRET=xyz", "invalid POSTGRES_PASSWORD=[redacted] JWT_SECRET=[redacted]")]
    public void DockerErrorSummaryKeepsLastLineWithoutSecrets(string error, string expected) =>
        Assert.Equal(expected, LocalCommands.Summary(error));

    [Fact]
    public void CustomNightlyHonorsTimeAndRunsRotationOnce()
    {
        var fake = Existing();
        var ops = Ops(fake);
        var due = new TimeOnly(10, 30);
        var now = DateTime.Today.AddHours(10);
        var rotations = 0;
        void Tick(int minutes) => ops.NightlyCore(now.AddMinutes(minutes), _ => { }, due, true, log =>
        {
            rotations++;
            log("Removed expired Staging backup 2026-01-01_00-00-00-000");
        });
        Tick(29);
        Assert.Empty(fake.Calls);
        Tick(30);
        Tick(45);
        Assert.Equal(1, rotations);
        Assert.Single(Records.History());
        var log = File.ReadAllText(Path.Combine(Records.Logs, $"backup-{now:yyyy-MM-dd}.log"));
        Assert.Contains("Nightly removed: Removed expired Staging backup 2026-01-01_00-00-00-000", log);
    }

    [Fact]
    public void NightlyKeepsTheNewestManualBackupsAndLogsEveryRemoval()
    {
        var fake = Existing();
        var ops = Ops(fake);
        for (int i = 1; i <= 7; i++) Published($"2026-01-{i:D2}_12-00-00-000", "Manual");
        for (int i = 1; i <= 6; i++) Published($"2026-01-{i:D2}_02-00-00-000", "Nightly");
        var now = DateTime.Today.AddHours(3);
        ops.NightlyCore(now, _ => { });
        var all = BackupStore.List(Records.Backups);
        Assert.Equal(BackupStore.KeepManual, all.Count(x => x.Kind == "Manual"));
        Assert.DoesNotContain(all, x => x.Id is "2026-01-01_12-00-00-000" or "2026-01-02_12-00-00-000");
        var log = File.ReadAllText(Path.Combine(Records.Logs, $"backup-{now:yyyy-MM-dd}.log"));
        Assert.Contains("Nightly removed expired backup: Manual 2026-01-01_12-00-00-000", log);
        Assert.Contains("Nightly removed expired backup: Manual 2026-01-02_12-00-00-000", log);
        // Today's new nightly plus the 4 newest older ones stay; the two oldest go.
        Assert.Contains("Nightly removed expired backup: Nightly 2026-01-01_02-00-00-000", log);
        Assert.Contains("Nightly removed expired backup: Nightly 2026-01-02_02-00-00-000", log);
    }

    [Fact]
    public void DeployAndRollbackOnlySwitchApplicationContainers()
    {
        var fake = Existing();
        var ops = Ops(fake);
        Assert.True(ops.Deploy(Old, Next, Plan(Next)));
        Assert.Equal(Old, Records.Rollback(Version.Parse(Next)).Previous.ToString());
        Assert.True(ops.Deploy(Next, Old, null));
        Assert.Equal(Old, ReleasePolicy.InstalledVersion(Root)!.ToString());
        Assert.Single(fake.Calls, c => c.Contains("efbundle"));
        Assert.All(fake.Calls.Where(c => c.Contains(" up ")), c => Assert.EndsWith("api client", c));
        Assert.False(Records.Pending);
    }

    [Fact]
    public void FailedSwitchRestoresPreviousPairOnlyOnSameSchema()
    {
        var fake = Existing();
        fake.FailSwitch = true;
        Assert.False(Ops(fake).Deploy(Old, Next, Plan(Next)));
        Assert.Equal(Old, fake.Active);
        Assert.False(Records.Pending);
    }

    [Fact]
    public void UncertainMigrationLeavesPendingAndBlocksMoreDeployments()
    {
        var fake = Existing();
        fake.FailMigration = true;
        Assert.Throws<IOException>(() => Ops(fake).Deploy(Old, Next, Plan(Next)));
        Assert.True(Records.Pending);
        Assert.Throws<InvalidDataException>(() => Ops(fake).Deploy(Old, Next, Plan(Next)));
        Assert.DoesNotContain(fake.Calls, c => c.Contains(" up "));
    }

    // Power cut before migrations: the database is unchanged, so the previous version comes back.
    [Fact]
    public void InterruptedUpdateBeforeMigrationsIsReverted()
    {
        var fake = Existing();
        fake.FailMigration = true;
        Assert.Throws<IOException>(() => Ops(fake).Deploy(Old, Next, Plan(Next)));
        fake.FailMigration = false;
        Assert.Equal("Reverted", Ops(fake).ResolvePending());
        Assert.False(Records.Pending);
        Assert.Equal(Old, fake.Active);
        Assert.Equal(Old, ReleasePolicy.InstalledVersion(Root)!.ToString());
        Assert.Single(Directory.GetFiles(Records.Logs, "failed-*.json"));
    }

    // Power cut after migrations: the database must never be downgraded, so the update is finished.
    [Fact]
    public void InterruptedUpdateAfterMigrationsIsFinished()
    {
        var fake = Existing();
        fake.MigrateTo = Initial + "\n20260102000000_Next";
        // Migrations finished and were recorded; the switch was interrupted.
        fake.FailSwitch = true;
        Assert.Throws<IOException>(() => Ops(fake).Deploy(Old, Next, Plan(Next) with { Schema = fake.MigrateTo }));
        fake.FailSwitch = false;
        Assert.True(Records.Pending);
        Assert.Equal("Finished", Ops(fake).ResolvePending());
        Assert.False(Records.Pending);
        Assert.Equal(Next, fake.Active);
        Assert.Equal(Next, ReleasePolicy.InstalledVersion(Root)!.ToString());
        using var receipt = JsonDocument.Parse(File.ReadAllText(Path.Combine(Records.Logs, $"release-{Next}.json")));
        Assert.Contains("20260102000000_Next", receipt.RootElement.GetProperty("migrationsAfter").GetString());
    }

    // Power cut while the migrations ran: nothing recorded them, so Resolve runs them again and
    // checks the result against the release before switching.
    [Fact]
    public void InterruptedUpdateDuringMigrationsRunsThemAgainBeforeFinishing()
    {
        var fake = Existing();
        var full = Initial + "\n20260102000000_Next\n20260102000001_More";
        fake.MigrateTo = Initial + "\n20260102000000_Next";
        fake.CrashAfterMigration = true;
        Assert.Throws<IOException>(() => Ops(fake).Deploy(Old, Next, Plan(Next) with { Schema = full }));
        Assert.True(Records.Pending);

        fake.CrashAfterMigration = false;
        fake.MigrateTo = full;
        Assert.Equal("Finished", Ops(fake).ResolvePending());
        Assert.Equal(2, fake.Calls.Count(c => c.Contains("efbundle")));
        Assert.Equal(Next, fake.Active);
    }

    [Fact]
    public void InterruptedUpdateIsNotFinishedWhenTheDatabaseDoesNotMatchTheRelease()
    {
        var fake = Existing();
        fake.MigrateTo = Initial + "\n20260102000000_Next";
        fake.CrashAfterMigration = true;
        Assert.Throws<IOException>(() => Ops(fake).Deploy(Old, Next,
            Plan(Next) with { Schema = Initial + "\n20260102000000_Next\n20260102000001_More" }));

        // Running the migrations again still does not reach the release's list.
        fake.CrashAfterMigration = false;
        Assert.Throws<InvalidDataException>(() => Ops(fake).ResolvePending());
        Assert.True(Records.Pending);
        Assert.Equal(Old, fake.Active);
    }

    // Power cut after .env was switched but before the receipt was written.
    [Fact]
    public void InterruptedUpdateAfterSwitchIsVerifiedAndKept()
    {
        var fake = Existing();
        Assert.True(Ops(fake).Deploy(Old, Next, Plan(Next)));
        var receipt = Path.Combine(Records.Logs, $"release-{Next}.json");
        File.Move(receipt, Path.Combine(Records.Logs, "pending-release.json"));
        Assert.Equal("Finished", Ops(fake).ResolvePending());
        Assert.True(File.Exists(receipt));
        Assert.Equal(Next, fake.Active);
    }

    [Fact]
    public void InterruptedUpdateIsNotResolvedWhenThePreUpdateBackupIsDamaged()
    {
        var fake = Existing();
        fake.FailMigration = true;
        Assert.Throws<IOException>(() => Ops(fake).Deploy(Old, Next, Plan(Next)));
        fake.FailMigration = false;
        var backup = BackupStore.List(Records.Backups).Single(x => x.Kind == "PreRelease");
        File.AppendAllText(Path.Combine(backup.Folder, "database.dump"), "damage");
        Assert.Throws<InvalidDataException>(() => Ops(fake).ResolvePending());
        Assert.True(Records.Pending);
    }

    [Fact]
    public void OwnerResetSendsThePasswordOnlyThroughStdin()
    {
        var fake = Existing();
        const string password = "New.Owner-Pass2027";
        Ops(fake).ResetOwner(Old, password);
        Assert.Equal("reset:" + password, fake.Owner);
        Assert.DoesNotContain(fake.Calls, c => c.Contains(password));
        Assert.Single(fake.Calls, c => c.EndsWith("--pull never api --reset-owner"));
    }

    [Theory]
    [InlineData(false, "New.Owner-Pass2027")]
    [InlineData(true, "short")]
    [InlineData(true, "has space in password")]
    public void OwnerResetNeverRunsOnOlderImagesOrWithWeakPasswords(bool supported, string password)
    {
        var fake = Existing();
        fake.OwnerReset = supported;
        Assert.ThrowsAny<Exception>(() => Ops(fake).ResetOwner(Old, password));
        Assert.DoesNotContain(fake.Calls, c => c.Contains("--reset-owner"));
        Assert.Null(fake.Owner);
    }

    [Fact]
    public void ForeignIdentityAndTransferMismatchBlockChanges()
    {
        var fake = Existing();
        fake.Foreign = true;
        Assert.Throws<OperationFailure>(() => Ops(fake).Deploy(Old, Next, Plan(Next)));
        fake.Foreign = false;
        fake.BadHash = true;
        Assert.Throws<InvalidDataException>(() => Ops(fake).Deploy(Old, Next, Plan(Next)));
        Assert.False(Records.Pending);
        Assert.DoesNotContain(fake.Calls, c => c.Contains("efbundle"));
    }

    [Theory]
    [InlineData("./../escape", TarEntryType.RegularFile)]
    [InlineData("/absolute", TarEntryType.RegularFile)]
    [InlineData("./link", TarEntryType.SymbolicLink)]
    public void RejectsUnsafeArchives(string name, TarEntryType type)
    {
        var file = Path.Combine(temp.FullName, "uploads.tar.gz");
        File.WriteAllBytes(file, Archive(name, type));
        Assert.Throws<InvalidDataException>(() => Lifecycle.CheckArchive(file));
    }

    [Fact]
    public void ChangedSchemaBlocksAutomaticRollback()
    {
        var fake = Existing();
        fake.FailSwitch = true;
        fake.MigrateTo = Initial + "\n20260102000000_Next";
        Assert.Throws<IOException>(() => Ops(fake).Deploy(Old, Next, Plan(Next) with { Schema = fake.MigrateTo }));
        Assert.True(Records.Pending);
        Assert.Single(fake.Calls, c => c.Contains(" up "));
        Assert.Equal(Old, ReleasePolicy.InstalledVersion(Root)!.ToString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RemovalPreservesDataOnForeignNetworkOrBadBackup(bool shared)
    {
        var fake = new Fake(Root);
        var ops = Ops(fake);
        ops.InstallCore(Plan(Next), "Test-password-123", null, null, true, () => { }, Create);
        fake.SharedNetwork = shared;
        fake.BadHash = true;
        fake.Calls.Clear();
        var unregistered = false;
        Assert.Throws<InvalidDataException>(() => ops.RecoverCore(Plan(Next), Plan(Next), true, () => { },
            p => Directory.CreateDirectory(p), () => unregistered = true, ""));
        Assert.False(unregistered);
        Assert.DoesNotContain(fake.Calls, c => c.StartsWith("volume rm") || c.StartsWith("network rm"));
        if (shared) Assert.DoesNotContain(fake.Calls, c => c.StartsWith("stop "));
        else Assert.Contains("start " + Client, fake.Calls);
    }

    [Fact]
    public void ResumeAndRetirePreserveBackupAndUnrecognizedFiles()
    {
        var fake = new Fake(Root);
        var ops = Ops(fake);
        ops.InstallCore(Plan(Next), "Test-password-123", null, null, true, () => { }, Create);
        void Add(string relative, string content = "fixture")
        {
            var file = Path.Combine(Root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, content);
        }
        Add("scripts/restaurant-release.json", """{"migrations":["20260101000000_Test"]}""");
        Add("src/RestaurantManagementSystem.Infrastructure/Migrations/20260101000000_Test.cs");
        Add("docs/manager.md");
        Add("docs/windows-install.md");
        Add(RestaurantSchedule.FormatFile, "native-v2");
        Add("Manager/RMS-Agent.exe");
        Add("Manager/unknown.txt");
        var pin = RestaurantSchedule.InstalledPin(Root);
        fake.Calls.Clear();
        var removed = false;
        string archive = "";
        void Recover(bool remove) => ops.RecoverCore(Plan(Next), Plan(Next), remove, () => { },
            p => archive = Directory.CreateDirectory(p).FullName, () =>
            {
                Assert.Contains("stop " + Client, fake.Calls);
                Assert.Equal(3, BackupStore.List(Records.Backups).Length);
                removed = true;
            }, pin);
        Recover(false);
        Assert.False(removed);
        Assert.DoesNotContain(fake.Calls, c => c.Contains("efbundle") || c.Contains("seed-owner"));
        Recover(true);
        Assert.True(removed);
        Assert.True(File.Exists(Path.Combine(archive, "Installation", "Manager", "unknown.txt")));
        Assert.True(File.Exists(Path.Combine(archive, "Installation", ".env")));
        Assert.False(File.Exists(Path.Combine(archive, "Installation", "Manager", "RMS-Agent.exe")));
        Assert.Equal(3, BackupStore.List(Path.Combine(archive, "Backups", "Production")).Length);
        Assert.Contains($"volume rm {Project}_postgres_data {Project}_restaurant_uploads", fake.Calls);
    }

    [Fact]
    public void UsbHistoryChecksIdentityAndContentBeforeRotation()
    {
        var fake = Existing();
        var volume = "volume1";
        var drive = new ExternalCopies(Root, _ => volume)
        { Destination = (_, site) => Path.Combine(temp.FullName, site) };
        drive.Execute("Configure", true, "E");
        Assert.Throws<InvalidOperationException>(() => drive.Execute("Configure", false, "E"));
        for (var i = 0; i < 5; i++)
        {
            Ops(fake).Backup(Old, "Manual");
            drive.Execute("Copy", true);
        }
        Assert.StartsWith("Verified 4 copies", drive.Execute("Verify", true));
        Assert.Equal(5, BackupStore.List(Records.Backups).Length);
        volume = "other";
        Assert.Throws<IOException>(() => drive.Execute("Copy", true));
        volume = "volume1";
        var dest = temp.GetDirectories().Single(x => x.Name.Length == 32);
        var copies = BackupStore.List(dest.FullName);
        Assert.Equal(4, copies.Length);
        File.AppendAllText(Path.Combine(copies[0].Folder, "database.dump"), "damage");
        Assert.Throws<InvalidDataException>(() => drive.Execute("Verify", true));
        // A damaged copy must not stop new copies. It leaves the history but stays on the drive for review.
        Ops(fake).Backup(Old, "Manual");
        Assert.StartsWith("Verified 2", drive.Execute("Copy", true));
        Assert.StartsWith("Verified 4 copies", drive.Execute("Verify", true));
        Assert.Equal(5, dest.GetDirectories().Length);
        Assert.StartsWith("Disabled", drive.Execute("Disable", true));
    }

    [Fact]
    public void VerifyBeforeLocalExpiryAndPreserveManual()
    {
        Create();
        for (int i = 1; i <= 13; i++)
        {
            var folder = Directory.CreateDirectory(Path.Combine(Records.Backups, $"2026-01-{i:D2}_00-00-00-000"));
            foreach (var file in new[] { "database.dump", "uploads.tar.gz", "images.txt" })
                File.WriteAllText(Path.Combine(folder.FullName, file), "content");
            BackupStore.Publish(folder.FullName, i <= 7 ? "Nightly" : i <= 12 ? "PreRelease" : "Manual");
        }
        var extra = Path.Combine(BackupStore.List(Records.Backups)[0].Folder, "unknown");
        File.WriteAllText(extra, "keep");
        Assert.Throws<InvalidDataException>(() => BackupStore.Rotate(Records.Backups));
        Assert.Equal(13, Records.History().Length);
        File.Delete(extra);
        BackupStore.Rotate(Records.Backups);
        var all = BackupStore.List(Records.Backups);
        Assert.Equal(5, all.Count(x => x.Kind == "Nightly"));
        Assert.Equal(3, all.Count(x => x.Kind == "PreRelease"));
        // A single manual backup is well within the limit, so it stays.
        Assert.Single(all, x => x.Kind == "Manual");
    }

    void Published(string id, string kind)
    {
        var folder = Directory.CreateDirectory(Path.Combine(Records.Backups, id));
        foreach (var file in new[] { "database.dump", "uploads.tar.gz", "images.txt" })
            File.WriteAllText(Path.Combine(folder.FullName, file), "content");
        BackupStore.Publish(folder.FullName, kind);
    }

    [Fact]
    public void DamagedOlderBackupIsKeptAndDoesNotStopTheNightlyBackup()
    {
        var fake = Existing();
        var ops = Ops(fake);
        for (int i = 1; i <= 7; i++) Published($"2026-01-{i:D2}_02-00-00-000", "Nightly");
        File.AppendAllText(Path.Combine(Records.Backups, "2026-01-03_02-00-00-000", "database.dump"), "damage");
        var result = ops.NightlyCore(DateTime.Today.AddHours(3), _ => { });
        Assert.Contains("Damaged backup folder kept for review: 2026-01-03_02-00-00-000", result);
        Assert.True(Directory.Exists(Path.Combine(Records.Backups, "2026-01-03_02-00-00-000")));
        Assert.Equal(5, BackupStore.List(Records.Backups, new List<string>()).Count(x => x.Kind == "Nightly"));
        var log = Path.Combine(Records.Logs, $"backup-{DateTime.Today:yyyy-MM-dd}.log");
        Assert.StartsWith("Backup recorded, but a damaged", ProductionRecords.NightlyEvent(log));
    }

    [Fact]
    public void ClockGoingBackwardsNeverExpiresTheNewBackup()
    {
        var fake = Existing();
        var ops = Ops(fake);
        // Slightly newer than the backup about to be made (named from the real clock): the clock
        // went back a little, within the one-day tolerance.
        // Dated the first moments of tomorrow: newer than today's backup, not "today's" nightly.
        var soon = DateTime.Today.AddDays(1);
        for (int i = 0; i < 6; i++) Published(soon.AddMilliseconds(i).ToString("yyyy-MM-dd_HH-mm-ss-fff"), "Nightly");
        var result = ops.NightlyCore(DateTime.Now, _ => { }, TimeOnly.MinValue);
        Assert.Contains("Rotation skipped", result);
        Assert.Equal(7, BackupStore.List(Records.Backups).Count(x => x.Kind == "Nightly"));
    }

    [Fact]
    public void ABackupDatedFarInTheFutureIsKeptAndDoesNotStopRotation()
    {
        var fake = Existing();
        var ops = Ops(fake);
        Published("2099-01-01_02-00-00-000", "Manual");
        for (int i = 1; i <= 6; i++) Published($"2026-01-{i:D2}_02-00-00-000", "Nightly");
        var result = ops.NightlyCore(DateTime.Today.AddHours(3), _ => { });
        Assert.Contains("Backup dated in the future kept for review: 2099-01-01_02-00-00-000", result);
        var all = BackupStore.List(Records.Backups);
        Assert.Equal(BackupStore.KeepNightly, all.Count(x => x.Kind == "Nightly"));
        Assert.Contains(all, x => x.Id == "2099-01-01_02-00-00-000");
    }

    [Fact]
    public void AMissingUsbDriveStillLetsLocalBackupsExpire()
    {
        var fake = Existing();
        var ops = Ops(fake);
        for (int i = 1; i <= 6; i++) Published($"2026-01-{i:D2}_02-00-00-000", "Nightly");
        Assert.Throws<IOException>(() => ops.NightlyCore(DateTime.Today.AddHours(3),
            _ => throw new IOException("USB drive not found")));
        Assert.Equal(BackupStore.KeepNightly,
            BackupStore.List(Records.Backups).Count(x => x.Kind == "Nightly"));
        var log = File.ReadAllText(Path.Combine(Records.Logs, $"backup-{DateTime.Today:yyyy-MM-dd}.log"));
        Assert.Contains("Nightly maintenance failed: USB backup incomplete", log);
    }

    [Fact]
    public void StagingCleanupProblemsAreAWarningNotAProductionFailure()
    {
        var fake = Existing();
        var ops = Ops(fake);
        var result = ops.NightlyCore(DateTime.Today.AddHours(3), _ => { }, null, true, log =>
        {
            log("Removed expired Staging backup 2026-01-01_00-00-00-000");
            throw new InvalidDataException("Staging containers are down");
        });
        Assert.Contains("Staging cleanup failed", result);
        var log = File.ReadAllText(Path.Combine(Records.Logs, $"backup-{DateTime.Today:yyyy-MM-dd}.log"));
        Assert.Contains("Nightly removed: Removed expired Staging backup 2026-01-01_00-00-00-000", log);
        Assert.Contains("Nightly backup recorded", log);
    }

    [Fact]
    public void AFailedBackupLeavesNoHalfWrittenFolder()
    {
        var fake = Existing();
        fake.BadHash = true;
        Assert.ThrowsAny<Exception>(() => Ops(fake).Backup(Old, "Manual"));
        Assert.Empty(Directory.GetDirectories(Records.Backups));
    }

    [Fact]
    public void ARecentDownloadIsRecentByItsPullDateNotItsBuildDate()
    {
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "rms-pull-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            const string id = "sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
            string OldBuild(string[] _) => "2020-01-01T00:00:00Z";
            var now = DateTimeOffset.UtcNow;
            Assert.False(PulledImages.Recent(OldBuild, id, now, folder));
            PulledImages.RecordPull(folder, id, now.AddHours(-3));
            Assert.True(PulledImages.Recent(OldBuild, id, now, folder));
            Assert.False(PulledImages.Recent(OldBuild, id, now.AddDays(3), folder));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void LowDiskSpaceIsNamedInTheNightlyLog()
    {
        var fake = Existing();
        var log = Path.Combine(Records.Logs, $"backup-{DateTime.Today:yyyy-MM-dd}.log");
        Assert.ThrowsAny<Exception>(() => Ops(fake, space: _ => throw new IOException("Less than 10 GiB free on D:\\"))
            .NightlyCore(DateTime.Today.AddHours(3), _ => { }));
        Assert.Contains("(Less than 10 GiB free on D:\\)", File.ReadAllText(log));
        Assert.StartsWith("The backup drive needs at least 10 GiB free", ProductionRecords.NightlyEvent(log));
    }

    [Fact]
    public void ScheduledRetryReusesLocalReceiptAndDoesNotRepeatSuccessfulWork()
    {
        var fake = Existing();
        var ops = Ops(fake);
        var today = DateTime.Today;
        ops.NightlyCore(today.AddHours(1), _ => throw new InvalidOperationException());
        Assert.Empty(fake.Calls);
        var due = today.AddHours(2);
        string? first = null;
        Assert.Throws<IOException>(() => ops.NightlyCore(due, item =>
        {
            first = item.Hash;
            throw new IOException("USB disconnected");
        }));
        Assert.NotNull(first);
        Assert.False(File.Exists(Path.Combine(Records.Logs, "nightly-complete.txt")));
        fake.Calls.Clear();
        var copies = 0;
        ops.NightlyCore(due, item => { copies++; Assert.Equal(first, item.Hash); });
        ops.NightlyCore(due, _ => copies++);
        Assert.Single(Records.History());
        Assert.Equal(1, copies);
        Assert.Empty(fake.Calls);
    }

    [Fact]
    public void RetriesOnlyTransientDownloads()
    {
        Assert.True(LocalCommands.Retry(["pull", "image"], "connection reset"));
        Assert.False(LocalCommands.Retry(["pull", "image"], "unauthorized connection reset"));
        Assert.False(LocalCommands.Retry(["compose", "up"], "unexpected EOF"));
    }
}
