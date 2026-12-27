using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace RestaurantManagementSystem.Operations.Core;

public sealed partial class Lifecycle
{
    private void Empty()
    {
        Require(!Lines(Run("ps", "-a", "--format", "{{.Names}}")).Any(n => n.StartsWith("rms-")) &&
            !Lines(Run("volume", "ls", "-q")).Any(n => n.StartsWith(Project + "_") || n.StartsWith("rms-")) &&
            !Lines(Run("network", "ls", "--format", "{{.Name}}")).Any(n => n.StartsWith(Project + "_")) &&
            !Lines(Run("image", "ls", "--format", "{{.Repository}}")).Any(n => n is "rms-api" or "rms-client"));
    }

    private void OwnedVolume(string name, string key)
    {
        var volume = Json(Run("volume", "inspect", name))[0];
        var labels = volume.GetProperty("Labels");
        Require(volume.GetProperty("Name").GetString() == name && volume.GetProperty("Driver").GetString() == "local" &&
            labels.GetProperty("com.docker.compose.project").GetString() == Project &&
            labels.GetProperty("com.docker.compose.volume").GetString() == key);
    }

    private void VerifyServer(ReleasePlan plan, string db, string? password)
    {
        var images = Images(plan.Version);
        foreach (var pair in plan.References) Require(images[pair.Key] == Image(pair.Value));
        Live(plan.Version, images, db);
        Require(History(db) == plan.Schema);
        if (password == null) Require(Sql(db, "SELECT 1 FROM public.employees WHERE \"Role\"=1 LIMIT 1") == "1");
        else Probe(password);
    }

    public void Install(ReleasePlan plan, string? password, string? restore, string? digest, bool apply,
        Action preflight, Action materialize)
    {
        Require(storage == root && (root is @"C:\RMS" or @"D:\RMS"));
        InstallCore(plan, password, restore, digest, apply, preflight, materialize);
    }

    internal void InstallCore(ReleasePlan plan, string? password, string? restore, string? digest, bool apply,
        Action preflight, Action materialize)
    {
        Require(!apply || (restore == null ? Regex.IsMatch(password ?? "", @"\A[A-Za-z0-9._!@%+-]{14,64}\z") : password == null));
        report("Checking local Docker, disk space and existing resources…");
        preflight();
        Engine();
        Empty();
        if (restore != null) Source(restore, digest ?? "");
        Prepare(plan, false);
        if (!apply) return;
        var images = Prepare(plan, true);
        foreach (var dependency in new[] { "postgres:16-alpine", "alpine:3.21" })
            if (Run("image", "ls", "-q", dependency) == "") Run("pull", dependency);
        preflight();
        Empty();
        report("Creating private restaurant folders…");
        materialize();
        Directory.CreateDirectory(Logs);
        Directory.CreateDirectory(Backups);
        var version = plan.Version;
        static string Secret() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        BackupStore.Write(Env, string.Join("\r\n", $"RMS_VERSION={version}", "POSTGRES_DB=restaurant", "POSTGRES_USER=rms",
            $"POSTGRES_PASSWORD={Secret()}", "JWT_ISSUER=RMS", "JWT_AUDIENCE=RMSClient", $"JWT_SECRET={Secret()}",
            "INITIAL_ADMIN_USERNAME=admin", "INITIAL_ADMIN_PASSWORD=", "INITIAL_ADMIN_FULL_NAME=Restaurant Owner", ""));
        Tag(plan, images);
        Model(version);
        report("Creating a new PostgreSQL database…");
        Compose(version, "up", "-d", "--no-build", "--pull", "never", "--wait", "--wait-timeout", "120", "db");
        var db = Inspect(version, Service.Database);
        OwnedVolume(Database, "postgres_data");
        if (restore != null) Restore(plan, Source(restore, digest!), db);
        report("Applying database migrations…");
        Migrate(version);
        Require(History(db) == plan.Schema);
        if (restore == null)
            docker.Run([.. Prefix, "run", "--rm", "--no-deps", "-T", "--pull", "never", "api", "--seed-owner"], version, password);
        report("Starting the restaurant and verifying services…");
        Compose(version, "up", "-d", "--no-build", "--pull", "never", "--wait", "--wait-timeout", "180");
        VerifyServer(plan, db, password);
        Backup(version, "Nightly");
    }

    internal static string Network(string raw, string[] ids)
    {
        var network = Json(raw)[0];
        Require(network.GetProperty("Labels").GetProperty("com.docker.compose.project").GetString() == Project &&
            network.GetProperty("Name").GetString() == Project + "_default" && ids.Distinct().Count() == 3 &&
            network.GetProperty("Containers").EnumerateObject().Select(x => x.Name).Order().SequenceEqual(ids.Order()));
        return Id(network.GetProperty("Id").GetString()!);
    }

    public void Recover(ReleasePlan current, ReleasePlan original, bool remove, Action check,
        Action<string> createArchive, Action unregister, string pin)
    {
        Require(root == storage && (root is @"C:\RMS" or @"D:\RMS"));
        RecoverCore(current, original, remove, check, createArchive, unregister, pin);
    }

    internal void RecoverCore(ReleasePlan current, ReleasePlan original, bool remove, Action check,
        Action<string> createArchive, Action unregister, string pin)
    {
        var version = current.Version;
        report("Checking the installed version, service ownership and database…");
        check();
        Engine();
        Require(AgentRegistration.ReadRelease(root).Version == version);
        Model(version);
        var db = Inspect(version, Service.Database);
        var api = Inspect(version, Service.Api);
        var client = Inspect(version, Service.Frontend);
        OwnedVolume(Database, "postgres_data");
        OwnedVolume(Uploads, "restaurant_uploads");
        VerifyServer(current, db, null);
        if (!remove)
        {
            Backup(version, "Manual");
            return;
        }

        void ExclusiveVolumes()
        {
            foreach (var (volume, owner) in new[] { (Database, db), (Uploads, api) })
                Require(Run("ps", "-aq", "--no-trunc", "--filter", "volume=" + volume) == owner);
        }
        ExclusiveVolumes();
        var network = Network(Run("network", "inspect", Project + "_default"), [db, api, client]);
        var expected = new Dictionary<string, string>();
        foreach (var plan in new[] { current, original })
            foreach (var pair in plan.References) expected[$"rms-{pair.Key}:{plan.Version}"] = pair.Value;
        var tags = Lines(Run("image", "ls", "--format", "{{.Repository}}:{{.Tag}}"))
            .Where(x => x.StartsWith("rms-api:") || x.StartsWith("rms-client:")).ToArray();
        Require(tags.Contains($"rms-api:{version}") && tags.Contains($"rms-client:{version}"));
        foreach (var tag in tags) Require(expected.ContainsKey(tag) && Image(tag) == Image(expected[tag]));
        var archive = root + "-Removed-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        createArchive(archive);
        Run("stop", client);
        try
        {
            var final = Backup(version, "Manual");
            Require(BackupStore.Verify(final.Folder).Hash == final.Hash);
            check();
            Require(Inspect(version, Service.Database) == db && Inspect(version, Service.Api) == api);
            OwnedVolume(Database, "postgres_data");
            OwnedVolume(Uploads, "restaurant_uploads");
            ExclusiveVolumes();
            Require(RestaurantSchedule.InstalledPin(root) == pin);
            unregister();
        }
        catch
        {
            Run("start", client);
            throw;
        }
        report("Removing verified restaurant resources and preserving the private archive…");
        Run("stop", api, db);
        Run("rm", client, api, db);
        Run("network", "rm", network);
        foreach (var tag in tags)
        {
            Require(Image(tag) == Image(expected[tag]));
            Run("image", "rm", "--no-prune", tag);
        }
        Directory.Move(root + "-Backups", Path.Combine(archive, "Backups"));
        Directory.Move(root + "-Logs", Path.Combine(archive, "Logs"));
        var installation = Path.Combine(archive, "Installation");
        Directory.Move(root, installation);
        OwnedVolume(Database, "postgres_data");
        OwnedVolume(Uploads, "restaurant_uploads");
        Require(RestaurantSchedule.InstalledPin(installation) == pin);
        Run("volume", "rm", Database, Uploads);
        var paths = RestaurantSchedule.Inventory(installation).Keys.ToList();
        var manager = Path.Combine(installation, "Manager");
        if (Directory.Exists(manager))
        {
            BackupStore.Folder(manager);
            foreach (var file in new[] { "RMS-Manager.exe", "RMS-Manager.exe.previous", "RMS-Manager-Update.exe",
                "RMS-Agent.exe", "RMS-Agent.exe.previous", "RMS-Agent.exe.sha256", "maintenance.ps1",
                "maintenance.ps1.previous", "RMS-Manager.exe.sha256" })
                if (File.Exists(Path.Combine(manager, file))) paths.Add("Manager/" + file);
        }
        foreach (var relative in paths)
        {
            var path = Path.Combine(installation, relative);
            BackupStore.Regular(path);
            File.Delete(path);
        }
    }
}
