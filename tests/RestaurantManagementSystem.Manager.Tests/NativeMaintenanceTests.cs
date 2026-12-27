using Rms.Staging;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using RestaurantManagementSystem.Manager.Core;
using RestaurantManagementSystem.Operations.Core;

namespace RestaurantManagementSystem.Operations.Tests;

public class NativeMaintenanceTests
{
    private sealed class Simulated : IServiceControl
    {
        public readonly List<Service> Writes = [];
        public readonly HashSet<Service> Stopped = [];
        public bool WrongFolder, Changed;
        private int reads;
        public Task<string> PlatformAsync(CancellationToken token) => Task.FromResult("linux/amd64");
        public Task<bool> FrontendAsync(Restaurant restaurant, CancellationToken token) => Task.FromResult(true);
        public Task<string> LogsAsync(string id, CancellationToken token) => throw new NotSupportedException();
        public Task<string> ImageAsync(Service service, Version version, CancellationToken token) => throw new NotSupportedException();

        public Task<string> InspectAsync(Restaurant restaurant, Service service, CancellationToken token)
        {
            var item = JsonNode.Parse(OperationsCoreTests.Fixture(service, restaurant.Environment == Deployment.Staging))!;
            item[0]!["Config"]!["Labels"]!["com.docker.compose.project.working_dir"] =
                WrongFolder && service == Service.Frontend ? "other" : "folder";
            item[0]!["Id"] = new string(Changed && ++reads > 3 ? 'f' : (char)('a' + (int)service), 64);
            if (Stopped.Contains(service)) item[0]!["State"]!["Status"] = "exited";
            return Task.FromResult(item.ToJsonString());
        }

        public Task StartAsync(string id, bool restart, CancellationToken token)
        {
            var service = (Service)(id[0] - 'a');
            if (restart) Assert.NotEqual(Service.Database, service);
            else Assert.True(Stopped.Remove(service));
            Writes.Add(service);
            return Task.CompletedTask;
        }

        public Task Run(bool restart, Action? check = null) =>
            new ServiceControl(new(Deployment.Production, "1.0.26"), "folder", this)
                .RestoreAsync(restart, check ?? (() => { }), default);
    }

    [Fact]
    public async Task StagingApprovalBindsReleaseAndContainerIdentity()
    {
        var docker = new Simulated();
        var control = new ServiceControl(new(Deployment.Staging,"1.0.26"),"folder",docker);
        var items = new List<Container>();
        foreach (var service in Enum.GetValues<Service>()) items.Add(await control.ReadAsync(service,default));
        var preview = new List<string>();
        var approval = NativeCare.Review(Care.Restart,"1.0.26",items,preview.Add);
        Assert.Single(preview);
        Assert.NotEqual(approval,NativeCare.Review(Care.Restart,"1.0.27",items,_ => {}));
        items[2] = items[2] with { Id = new string('d',64) };
        Assert.NotEqual(approval,NativeCare.Review(Care.Restart,"1.0.26",items,_ => {}));
        await Assert.ThrowsAsync<OperationFailure>(() => control.RestoreAsync(true,()=>{},default,items));
        Assert.Empty(docker.Writes);
        items[1] = items[1] with { Health = Health.Stopped };
        Assert.Throws<InvalidDataException>(() => NativeCare.Review(Care.Restart,"1.0.26",items,_ => {}));
        preview.Clear();
        NativeCare.Review(Care.Recover,"1.0.26",items,preview.Add);
        Assert.Equal("Plan Start stopped Staging Api",Assert.Single(preview));
    }

    [Fact]
    public void StagingStorageSeparatesSystemAndDataSpace()
    {
        var lines = NativeCare.Storage("Images|1GB|0B (0%)","rms-api:1.0.26|1GB|abcdef\nrms-api-staging:1.0.26|1GB|abc",
            [("C:",(10L<<30)-1),("D:",10L<<30)]).ToArray();
        Assert.Equal(4,lines.Length);
        Assert.Contains("Deployment blocked",lines[0]);
        Assert.Contains("Low headroom",lines[1]);
        Assert.Contains("rms-api-staging",lines[3]);
    }
    [Fact]
    public async Task RecoveryStartsOnlyStoppedServicesInOrder()
    {
        var docker = new Simulated();
        docker.Stopped.UnionWith(Enum.GetValues<Service>());
        await docker.Run(false);
        await docker.Run(false);
        Assert.Equal([Service.Database, Service.Api, Service.Frontend], docker.Writes);
    }

    [Fact]
    public async Task RestartPreservesDatabase()
    {
        var docker = new Simulated();
        docker.Stopped.Add(Service.Database);
        await Assert.ThrowsAsync<OperationFailure>(() => docker.Run(true));
        Assert.Empty(docker.Writes);
        docker.Stopped.Clear();
        await docker.Run(true);
        Assert.Equal([Service.Api, Service.Frontend], docker.Writes);
    }

    [Fact]
    public async Task RefuseForeignOrChangedStackBeforeWrites()
    {
        var docker = new Simulated { WrongFolder = true };
        docker.Stopped.Add(Service.Database);
        await Assert.ThrowsAsync<OperationFailure>(() => docker.Run(false));
        docker.WrongFolder = false;
        docker.Changed = true;
        await Assert.ThrowsAsync<OperationFailure>(() => docker.Run(false));
        docker.Changed = false;
        await Assert.ThrowsAsync<OperationFailure>(() => docker.Run(false, () => throw new OperationFailure(Failure.Pending)));
        Assert.Empty(docker.Writes);
    }

    [Theory]
    [InlineData(@"C:\RMS", false)]
    [InlineData(@"D:\RMS", false)]
    [InlineData(@"D:\Developer", true)]
    public void MatchOnlyReviewedBackupLaunchers(string root, bool checkout)
    {
        var config = new JsonObject
        {
            ["root"] = root,
            ["hashes"] = new JsonObject { [@"scripts\nightly-backup.ps1"] = new string('B', 64) }
        };
        if (checkout) config["retention"] = true;
        using var stream = typeof(BackupLauncher).Assembly.GetManifestResourceStream(checkout ? "checkout.template" : "restaurant.template")!;
        using var reader = new StreamReader(stream);
        var code = reader.ReadToEnd().ReplaceLineEndings("\n").Split("$launcher = @'\n")[1].Split("\n'@")[0]
            .Replace(@"D:\RMS", root).Replace("__JOB__", "backup").Replace("__AT__", "02:00")
            .Replace(checkout ? "__CONFIG__" : "__KIT__", config.ToJsonString());
        string Encode(string text) => BackupLauncher.Prefix + Convert.ToBase64String(Encoding.Unicode.GetBytes(text));
        BackupLauncher.Validate(root, Encode(code));
        if (!checkout)
        {
            var images = "# RMS-Retention-v2 Production\n" + code.Replace("if ('backup' -eq", "if ('images' -eq");
            BackupLauncher.Validate(root, Encode(images), images: true);
            Assert.Throws<InvalidDataException>(() => BackupLauncher.Validate(root, Encode(code), images: true));
            Assert.Throws<InvalidDataException>(() => BackupLauncher.Validate(root, Encode(images)));
        }
        Assert.Throws<InvalidDataException>(() => BackupLauncher.Validate("different", Encode(code)));
        Assert.Throws<InvalidDataException>(() => BackupLauncher.Validate(root, Encode(code + "\nexit")));
    }

    [Fact]
    public void ManualBackupRequiresExactFilesAndPreservesNightly()
    {
        var tmp = Directory.CreateTempSubdirectory();
        try
        {
            var records = new ProductionRecords(Path.Combine(tmp.FullName, "RMS"));
            string Backup(string date)
            {
                var folder = Directory.CreateDirectory(Path.Combine(records.Backups, date)).FullName;
                foreach (var file in new[] { "database.dump", "images.txt", "uploads.tar.gz" })
                    File.WriteAllText(Path.Combine(folder, file), "data");
                return folder;
            }
            var old = Backup("2026-12-27_02-00-00-000");
            records.RecordManual(old, true);
            var meta = Path.Combine(old, "rms-backup.json");
            File.WriteAllText(meta, File.ReadAllText(meta).Replace("Manual", "Nightly"), Encoding.UTF8);
            var next = Backup("2026-12-27_13-21-02-902");
            records.RecordManual(next, true);
            Assert.Throws<InvalidDataException>(() => records.RecordManual(next, true));
            Assert.Equal(["Manual", "Nightly"], records.History().Select(x => x.Kind));
            File.WriteAllText(Path.Combine(next, "database.dump"), "");
            Assert.Equal("Incomplete", records.History()[0].Kind);
            Assert.Throws<InvalidDataException>(() => records.RecordManual(tmp.FullName, true));
        }
        finally { tmp.Delete(true); }
    }

    [Fact]
    public void RollbackRequiresReceiptAndUnchangedMigrations()
    {
        var tmp = Directory.CreateTempSubdirectory();
        try
        {
            var records = new ProductionRecords(Path.Combine(tmp.FullName, "RMS"));
            Directory.CreateDirectory(records.Logs);
            var current = new Version(1, 0, 26);
            var id = "sha256:" + new string('a',64);
            void Save(string after) => File.WriteAllText(Path.Combine(records.Logs, "release-1.0.26.json"),
                JsonSerializer.Serialize(new { environment = "Production", version = "1.0.26", previous = "1.0.21",
                    commit = new string('b',40), migrationsBefore = "A", migrationsAfter = after, previousImages = new { api = id, client = id } }));
            Save("B");
            Assert.Throws<InvalidDataException>(() => records.Rollback(current));
            Save("A");
            Assert.Equal(new Version(1,0,21), records.Rollback(current).Previous);
            File.WriteAllText(Path.Combine(records.Logs, "pending-release.json"), "{}");
            Assert.Throws<InvalidDataException>(() => records.Rollback(current));
        }
        finally { tmp.Delete(true); }
    }

    [Fact]
    public void NeverEchoUntrustedLogMessages()
    {
        Assert.Null(ProductionRecords.Alert("raw secret"));
        Assert.Equal("2026-12-27T16:59:34 UTC   FAIL",
            ProductionRecords.Alert("2026-12-27T16:59:34Z fail: secret"));
        Assert.Equal("2026-12-27T16:59:34 UTC   HTTP 503",
            ProductionRecords.Alert("2026-12-27T16:59:34Z GET /private HTTP/1.1\" 503 data"));
    }
}
