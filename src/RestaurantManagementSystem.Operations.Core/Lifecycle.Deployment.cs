using System.Text.Json;
using System.Text.RegularExpressions;

namespace RestaurantManagementSystem.Operations.Core;

public sealed partial class Lifecycle
{
    private void Model(string version)
    {
        var model = Json(Compose(version, "config", "--format", "json"));
        Require(model.GetProperty("name").GetString() == Project);
        var services = model.GetProperty("services");
        Require(services.EnumerateObject().Count() == 3);
        foreach (var key in new[] { "api", "client", "db" })
        {
            var service = services.GetProperty(key);
            Require(service.GetProperty("image").GetString() == (key == "db" ? "postgres:16-alpine" : $"rms-{key}:{version}"));
            if (service.TryGetProperty("container_name", out var name)) Require(name.GetString() == "rms-" + key);
            if (key == "client")
            {
                Require(service.GetProperty("ports")[0].GetProperty("published").ToString() == "8080");
                continue;
            }
            var mount = service.GetProperty("volumes").EnumerateArray().Single();
            var source = mount.GetProperty("source").GetString()!;
            Require(mount.GetProperty("type").GetString() == "volume" &&
                model.GetProperty("volumes").GetProperty(source).GetProperty("name").GetString() == (key == "db" ? Database : Uploads) &&
                mount.GetProperty("target").GetString() == (key == "db" ? "/var/lib/postgresql/data" : "/app/wwwroot/uploads"));
        }
    }

    private void Migrate(string version) =>
        Compose(version, "run", "--rm", "--no-deps", "-T", "--pull", "never", "--entrypoint", "/app/efbundle", "api");

    private void Live(string version, Dictionary<string, string> images, string db)
    {
        Require(Inspect(version, Service.Database) == db);
        Inspect(version, Service.Api, images);
        Inspect(version, Service.Frontend, images);
        Probe(null);
    }

    private void Switch(string version, Dictionary<string, string> images, string db, string history)
    {
        Model(version);
        foreach (var pair in images) Require(Image($"rms-{pair.Key}:{version}") == pair.Value);
        Require(Inspect(version, Service.Database) == db && History(db) == history);
        Compose(version, "up", "-d", "--no-deps", "--no-build", "--pull", "never", "--wait", "--wait-timeout", "150", "api", "client");
        Live(version, images, db);
        Require(History(db) == history);
    }

    private static string Normalize(string value) => value.ReplaceLineEndings("\n").TrimEnd('\n');

    internal static string RollbackEvidence(JsonElement record, string from, string to, string history,
        Dictionary<string, string> running, Dictionary<string, string> target)
    {
        var commit = record.GetProperty("commit").GetString() ?? "";
        Require(Regex.IsMatch(commit, @"\A[a-f0-9]{40}\z") && Version.Parse(from) > Version.Parse(to) &&
            record.GetProperty("environment").GetString() == "Production" &&
            record.GetProperty("version").GetString() == from && record.GetProperty("previous").GetString() == to &&
            history.Length != 0 && Normalize(record.GetProperty("migrationsBefore").GetString()!) == history &&
            Normalize(record.GetProperty("migrationsAfter").GetString()!) == history);
        foreach (var key in new[] { "api", "client" })
            Require(record.GetProperty("images").GetProperty(key).GetString() == running[key] &&
                record.GetProperty("previousImages").GetProperty(key).GetString() == target[key]);
        return commit;
    }

    // Caller owns the Production maintenance gate. Null plan selects the recorded local pair only.
    public bool Deploy(string from, string to, ReleasePlan? plan)
    {
        var rollback = plan == null;
        var current = new Restaurant(Deployment.Production, from);
        _ = new Restaurant(Deployment.Production, to);
        Require(rollback ? Version.Parse(to) < Version.Parse(from) : plan!.Version == to && Version.Parse(to) > Version.Parse(from));
        var receipt = Path.Combine(Logs, rollback ? $"rollback-{from}.json" : $"release-{to}.json");
        BackupStore.Folder(Logs);
        BackupStore.Folder(root);
        BackupStore.Regular(Env);
        var original = File.ReadAllText(Env);
        var originalHash = BackupStore.Digest(Env);
        bool Unchanged() => BackupStore.Digest(Env) == originalHash && File.ReadAllText(Env) == original;
        Require(!Path.Exists(Pending) && !Path.Exists(receipt) &&
            Regex.Matches(original, @"(?im)^\s*(?:export\s+)?RMS_VERSION\s*=").Count == 1 &&
            Lines(original.ReplaceLineEndings("\n")).Contains($"RMS_VERSION={current.Version}"));
        var compose = Path.Combine(root, "docker-compose.yml");
        BackupStore.Regular(compose);
        using var locked = File.OpenRead(compose);
        Space(root);
        Space(storage);
        Space(Environment.SystemDirectory);
        Engine();
        Model(from);
        Model(to);
        var old = Images(from);
        var db = Inspect(from, Service.Database);
        Live(from, old, db);
        var before = History(db);
        Dictionary<string, string> candidate;
        string commit;
        if (plan == null)
        {
            var proof = Path.Combine(Logs, $"release-{from}.json");
            BackupStore.Regular(proof);
            candidate = Images(to);
            commit = RollbackEvidence(Json(File.ReadAllText(proof)), from, to, before, old, candidate);
        }
        else
        {
            plan.CheckPrefix(before);
            commit = plan.Commit;
            candidate = Prepare(plan, true);
            Tag(plan, candidate);
        }
        var backup = Backup(from, "PreRelease").Folder;
        Space(storage);
        Space(root);
        Live(from, old, db);
        Require(History(db) == before && Unchanged());
        foreach (var pair in candidate) Require(Image($"rms-{pair.Key}:{to}") == pair.Value);
        string Record(string? after) => rollback
            ? JsonSerializer.Serialize(new
            {
                environment = "Production",
                from,
                to,
                rejectedCommit = commit,
                images = candidate,
                previousImages = old,
                backup,
                migrations = before
            })
            : JsonSerializer.Serialize(new
            {
                environment = "Production",
                version = to,
                previous = from,
                commit,
                references = plan!.References,
                images = candidate,
                previousImages = old,
                backup,
                migrationsBefore = before,
                migrationsAfter = after
            });
        BackupStore.Write(Pending, Record(null));
        var after = before;
        if (plan != null)
        {
            report("Applying and verifying database migrations…");
            Migrate(to);
            after = History(db);
            Require(after == plan.Schema);
            BackupStore.Write(Pending, Record(after), true);
        }
        report("Switching API and frontend and checking health…");
        try
        {
            Require(Unchanged());
            Switch(to, candidate, db, after);
            Require(Unchanged());
            BackupStore.Write(Env, Regex.Replace(original, @"(?m)^RMS_VERSION=[0-9.]+(?=\r?$)", "RMS_VERSION=" + to), true);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or OperationFailure or HttpRequestException)
        {
            // Never replay an uncertain Docker command or restore a database automatically.
            if (before != after || !Unchanged() || History(db) != before) throw;
            Switch(from, old, db, before);
            File.Move(Pending, Path.Combine(Logs, $"failed-{Guid.NewGuid():N}.json"));
            return false;
        }
        File.Move(Pending, receipt);
        return true;
    }
}
