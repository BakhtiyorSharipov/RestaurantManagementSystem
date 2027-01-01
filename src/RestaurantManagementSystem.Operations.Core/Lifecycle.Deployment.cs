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
                migrationsAfter = after,
                // The migration list the release expects, so an interrupted update can be finished
                // and checked against it (see ResolvePending).
                schema = plan?.Schema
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
        catch (Exception error) when (error is IOException or InvalidDataException or OperationFailure or HttpRequestException or TimeoutException)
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

    // Caller owns the Production maintenance gate. Finishes or reverts an update interrupted by a power cut,
    // crash or timeout. The database is never downgraded: once migrations ran, only finishing is possible.
    public string ResolvePending()
    {
        BackupStore.Folder(Logs);
        BackupStore.Regular(Pending);
        var record = Json(File.ReadAllText(Pending));
        Require(record.GetProperty("environment").GetString() == "Production");
        var rollback = record.TryGetProperty("from", out _);
        var from = record.GetProperty(rollback ? "from" : "previous").GetString()!;
        var to = record.GetProperty(rollback ? "to" : "version").GetString()!;
        _ = new Restaurant(Deployment.Production, from);
        _ = new Restaurant(Deployment.Production, to);
        Dictionary<string, string> Pair(string name) => record.GetProperty(name).EnumerateObject()
            .ToDictionary(p => p.Name, p => p.Value.GetString()!);
        var target = Pair("images");
        var old = Pair("previousImages");
        var before = Normalize(record.GetProperty(rollback ? "migrations" : "migrationsBefore").GetString()!);
        string? recorded = rollback ? before :
            record.GetProperty("migrationsAfter").ValueKind == JsonValueKind.String
                ? Normalize(record.GetProperty("migrationsAfter").GetString()!) : null;
        // The backup taken before the update must still be intact: it is the way back if anything goes wrong.
        BackupStore.Verify(record.GetProperty("backup").GetString()!);
        var receipt = Path.Combine(Logs, rollback ? $"rollback-{from}.json" : $"release-{to}.json");
        Require(!Path.Exists(receipt));
        BackupStore.Regular(Env);
        var env = File.ReadAllText(Env);
        var configured = Regex.Matches(env, @"(?m)^RMS_VERSION=([0-9.]+)\r?$");
        Require(configured.Count == 1 && configured[0].Groups[1].Value is var running && (running == from || running == to));
        var version = configured[0].Groups[1].Value;
        Engine();
        Model(from);
        Model(to);
        report("Starting the database and reading its migration history…");
        Compose(version, "up", "-d", "--no-deps", "--no-build", "--pull", "never", "--wait", "--wait-timeout", "150", "db");
        var db = Inspect(version, Service.Database);
        var history = Normalize(History(db));
        if (version == to)
        {
            // Power was lost after the switch was recorded in .env: verify and keep the new release.
            report("Checking the updated release…");
            Switch(to, target, db, History(db));
            File.Move(Pending, receipt);
            return "Finished";
        }
        if (history == before)
        {
            // The database was not changed, so restoring the previous applications is safe.
            report("Restoring the previous release…");
            Switch(from, old, db, History(db));
            File.Move(Pending, Path.Combine(Logs, $"failed-{Guid.NewGuid():N}.json"));
            return "Reverted";
        }
        Require(!rollback && (before.Length == 0 || history.StartsWith(before + "\n", StringComparison.Ordinal)));
        if (recorded == null)
        {
            // Power was lost while the migrations were running, so the database may be only partly
            // updated. Run them again (already applied ones are skipped) before switching.
            report("Completing the database update…");
            Migrate(to);
            history = Normalize(History(db));
            var expected = record.TryGetProperty("schema", out var schema) && schema.ValueKind == JsonValueKind.String
                ? Normalize(schema.GetString()!) : null;
            Require(expected != null ? history == expected
                : before.Length == 0 || history.StartsWith(before + "\n", StringComparison.Ordinal));
        }
        else Require(recorded == history);
        report("Database already updated. Finishing the update…");
        Switch(to, target, db, History(db));
        var finished = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Pending))!.AsObject();
        finished["migrationsAfter"] = History(db);
        BackupStore.Write(Pending, finished.ToJsonString(), true);
        BackupStore.Write(Env, Regex.Replace(env, @"(?m)^RMS_VERSION=[0-9.]+(?=\r?$)", "RMS_VERSION=" + to), true);
        File.Move(Pending, receipt);
        return "Finished";
    }
}
