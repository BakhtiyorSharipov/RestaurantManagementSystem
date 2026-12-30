using System.Text.Json;
using System.Text.RegularExpressions;
using RestaurantManagementSystem.Operations.Core;

namespace Rms.Staging;

internal sealed partial class Stage
{
    private const string HistorySql = """SELECT "MigrationId" FROM public."__EFMigrationsHistory" ORDER BY 1""";
    private const string Purpose = "rms-recovery-test";
    private string Schema()
    {
        var folder = Path.Combine(Source, "src", "RestaurantManagementSystem.Infrastructure", "Migrations");
        Safe(folder);
        var ids = Directory.GetFiles(folder, "*.cs").Select(Path.GetFileNameWithoutExtension)
            .Where(n => Regex.IsMatch(n!, @"\A[0-9]{14}_[A-Za-z0-9_]+\z")).Order(StringComparer.Ordinal).ToArray();
        Need(ids.Length > 0);
        return string.Join("\n", ids);
    }

    private void Recovery(Care action, string backup, string? sandbox, bool keep, List<(string, string, Action)> plans)
    {
        var folder = Path.Combine(Copies, backup);
        var evidence = VerifyFolder(folder);
        if (action == Care.Sandboxes)
        {
            foreach (var name in Lines(Run("ps", "-a", "--filter", "label=purpose=" + Purpose, "--format", "{{.Names}}")))
            {
                if (!name.EndsWith("-db", StringComparison.Ordinal) || !MaintenancePolicy.ValidSandbox(name[..^3])) continue;
                try { Identity(name[..^3], evidence); report("Match " + name[..^3]); }
                catch (Exception e) when (e is IOException or InvalidDataException or KeyNotFoundException or JsonException or InvalidOperationException)
                { report("Skipped an unmatched or unverified recovery sandbox."); }
            }
        }
        else if (action == Care.RemoveSandbox)
        {
            var identity = Identity(sandbox!, evidence);
            plans.Add(($"Remove {sandbox}-db, {sandbox}-data and {sandbox}-uploads", identity + evidence,
                () => RemoveSandbox(sandbox!, identity, evidence)));
        }
        else
        {
            var schema = Schema();
            plans.Add(($"Test {backup} offline. " + (keep ? "Keep the sandbox." : "Remove on success."), evidence + schema,
                () => Restore(folder, evidence, schema, keep)));
        }
    }

    private string Disk(string name)
    {
        var disk = Json(Run("volume", "inspect", name))[0];
        Need(Field(disk, "Name") == name && Field(disk, "Driver") == "local" &&
            Field(disk.GetProperty("Labels"), "purpose") == Purpose &&
            disk.GetProperty("Options").ValueKind == JsonValueKind.Null, "Unexpected sandbox volume.");
        return Field(disk, "CreatedAt");
    }

    internal string Identity(string prefix, string evidence)
    {
        Need(MaintenancePolicy.ValidSandbox(prefix));
        var item = Json(Run("container", "inspect", prefix + "-db"))[0];
        var id = Id(Field(item, "Id"));
        var config = item.GetProperty("Config");
        var mounts = item.GetProperty("Mounts");
        Need(Field(item, "Name") == "/" + prefix + "-db" && Field(config, "Image") == Postgres &&
            Field(config.GetProperty("Labels"), "purpose") == Purpose &&
            Field(item.GetProperty("HostConfig"), "NetworkMode") == "none" &&
            item.GetProperty("State").GetProperty("Running").GetBoolean() && mounts.GetArrayLength() == 2);
        var identity = id;
        foreach (var (suffix, path) in new[] { ("-data", "/var/lib/postgresql/data"), ("-uploads", "/restored") })
        {
            var name = prefix + suffix;
            identity += "|" + Disk(name);
            Need(Run("ps", "-aq", "--no-trunc", "--filter", "volume=" + name) == id &&
                mounts.EnumerateArray().Count(m => Field(m, "Type") == "volume" && Field(m, "Name") == name && Field(m, "Destination") == path) == 1);
        }
        for (int i = 0; i < 2; i++)
            Need(Run("exec", id, "sha256sum", "/backup/" + Files[i]).Split(' ')[0].ToUpperInvariant() == evidence.Split('|')[i]);
        return identity;
    }

    private void RemoveSandbox(string prefix, string identity, string evidence)
    {
        Need(Identity(prefix, evidence) == identity, "Sandbox changed.");
        var parts = identity.Split('|');
        Run("container", "rm", "-f", parts[0]);
        var names = new[] { prefix + "-data", prefix + "-uploads" };
        for (int i = 0; i < 2; i++)
            Need(Disk(names[i]) == parts[i + 1] && Run("ps", "-aq", "--filter", "volume=" + names[i]) == "");
        Run("volume", "rm", names[0], names[1]);
        report("Removed verified sandbox " + prefix);
    }

    private void Restore(string folder, string evidence, string schema, bool keep)
    {
        Space();
        Need(VerifyFolder(folder) == evidence);
        using var dumpLock = File.OpenRead(Path.Combine(folder, Files[0]));
        using var archiveLock = File.OpenRead(Path.Combine(folder, Files[1]));
        var expected = Lifecycle.CheckArchive(Path.Combine(folder, Files[1]));
        var prefix = "rms-recovery-" + Guid.NewGuid().ToString("N");
        report("Sandbox " + prefix);
        foreach (var suffix in new[] { "-data", "-uploads" })
        {
            var volume = prefix + suffix;
            Need(Run("volume", "ls", "-q", "--filter", "name=" + volume) == "");
            Need(Run("volume", "create", "--label", "purpose=" + Purpose, volume) == volume);
            Disk(volume);
        }
        var id = Id(Run("run", "-d", "--pull=never", "--network", "none", "--restart=no", "--name", prefix + "-db", "--label", "purpose=" + Purpose,
            "-e", "POSTGRES_PASSWORD=" + Guid.NewGuid().ToString("N"), "-e", "POSTGRES_DB=recovery",
            "--mount", $"type=volume,source={prefix}-data,target=/var/lib/postgresql/data",
            "--mount", $"type=volume,source={prefix}-uploads,target=/restored", Postgres));
        string Exec(params string[] args) => Run(["exec", id, .. args]);
        Exec("sh", "-c", "for i in $(seq 1 60); do pg_isready -q -h 127.0.0.1 -U postgres -d recovery && exit 0; sleep 1; done; exit 1");
        Exec("mkdir", "/backup");
        foreach (var name in Files.Take(2)) Run("cp", Path.Combine(folder, name), id + ":/backup/" + name);
        var identity = Identity(prefix, evidence);
        Need(identity.StartsWith(id + "|", StringComparison.Ordinal));
        Exec("pg_restore", "--list", "/backup/database.dump");
        Exec("pg_restore", "--exit-on-error", "--single-transaction", "--no-owner", "--no-privileges", "-U", "postgres", "-d", "recovery", "/backup/database.dump");
        string Query(string sql) => Exec("psql", "-XqAt", "-v", "ON_ERROR_STOP=1", "-U", "postgres", "-d", "recovery", "-c", sql);
        Need(Query(HistorySql) == schema, "Restored migration history differs from checkout.");
        var tables = Lines(Query("SELECT tablename FROM pg_tables WHERE schemaname='public' ORDER BY 1"));
        foreach (var name in "__EFMigrationsHistory categories employees expense_categories expenses order_items order_item_options order_number_counters orders payments product_options products restaurant_settings".Split())
            Need(tables.Contains(name), "Missing restored table.");
        foreach (var table in tables)
        {
            Need(Regex.IsMatch(table, @"\A[a-zA-Z0-9_]+\z"));
            Need(long.TryParse(Query($"SELECT count(*) FROM public.\"{table}\""), out _));
        }
        Exec("gzip", "-t", "/backup/uploads.tar.gz");
        Exec("tar", "-xzf", "/backup/uploads.tar.gz", "-C", "/restored");
        foreach (var (path, hash) in expected)
            Need(Exec("sha256sum", "/restored/" + path).Split(' ')[0].ToUpperInvariant() == hash);
        report($"Recovery verified: {tables.Length} tables, {Lines(schema).Length} migrations, {expected.Count} files.");
        if (!keep) RemoveSandbox(prefix, identity, evidence);
    }
}
