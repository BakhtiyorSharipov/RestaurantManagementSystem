using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using RestaurantManagementSystem.Operations.Core;

namespace Rms.Staging;

// Only the developer Manager supplies the engine and checkout. Neither is selected by a receipt.
internal sealed partial class Stage(string root, string current, IDockerCommands docker, Action<string> report)
{
    private readonly Restaurant site = new(Deployment.Staging, current);
    private readonly string Logs = Records.Logs;
    private readonly string Copies = MaintenancePolicy.Folder;
    private readonly Func<Func<CancellationToken, Task>, Task> gate =
        operation => MaintenanceGate.RunAsync(new Restaurant(Deployment.Staging, current), operation);
    private readonly Func<Uri, bool> ready = Probe;
    private const string Postgres = "postgres:16-alpine";
    private static readonly string[] Apps = ["api", "client"];
    private static readonly string[] Files = ["database.dump", "uploads.tar.gz", "images.txt"];
    internal string Source { get => field ?? root; init; }
    private string Env => Path.Combine(root, ".env.staging");
    private string Pending => Path.Combine(Logs, "pending.json");
    private static void Need(bool ok, string message = "Staging verification failed. Refresh and inspect the local records.")
    {
        if (!ok) throw new InvalidDataException(message);
    }
    private static string[] Lines(string text) => text.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);
    private static JsonElement Json(string data) => JsonSerializer.Deserialize<JsonElement>(data,
        new JsonSerializerOptions { AllowDuplicateProperties = false });
    private static string Field(JsonElement data, string field) => data.GetProperty(field).GetString() ?? "";
    private static string Id(string value)
    {
        Need(Regex.IsMatch(value, @"\A[a-f0-9]{64}\z"));
        return value;
    }
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static string Digest(string path)
    {
        using var file = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(file));
    }
    private static void Safe(string path)
    {
        for (string? part = path; part != null; part = Path.GetDirectoryName(part))
            Need(!File.GetAttributes(part).HasFlag(FileAttributes.ReparsePoint), "Redirected Staging path.");
    }
    private string Run(params string[] args) => docker.Run(args);
    private string Compose(string version, params string[] args) =>
        docker.Run(["compose", "--project-name", "rms-staging", "--env-file", Env,
            .. (Source == root ? Array.Empty<string>() : new[] { "--project-directory", root }),
            "-f", Path.Combine(Source, "docker-compose.staging.yml"), .. args], version);

    private void Check()
    {
        OperationsPolicy.CheckRoot(Source);
        OperationsPolicy.VerifiedHash(Source, "docker-compose.staging.yml");
        Safe(Logs);
        Safe(Path.Combine(Source, ".git", "HEAD"));
        Safe(Path.Combine(Source, "docker-compose.staging.yml"));
        Safe(Env);
        Need(!Path.Exists(Pending), "Incomplete deployment. Inspect Staging before retrying.");
        Need(File.ReadLines(Env).Single(x => x.StartsWith("RMS_VERSION=", StringComparison.Ordinal)) == "RMS_VERSION=" + current);
        Need(Run("context", "inspect", "desktop-linux", "--format", "{{.Endpoints.docker.Host}}") == "npipe:////./pipe/dockerDesktopLinuxEngine"
            && Run("version", "--format", "{{.Server.Os}}/{{.Server.Arch}}") == "linux/amd64", "Check Docker Desktop Linux engine.");
    }

    private readonly Action<string> checkSpace = path =>
    {
        var drive = new DriveInfo(Path.GetPathRoot(path)!);
        Need(drive.AvailableFreeSpace >= 10L << 30, $"Low space on {drive.Name}. Keep 10 GiB free.");
    };

    private void Space()
    {
        foreach (var path in new[] { Environment.SystemDirectory, root, Copies }) checkSpace(path);
    }

    private (string Id, string Image) Inspect(string version, Service service)
    {
        var target = new Restaurant(Deployment.Staging, version);
        var raw = Run("container", "inspect", target.Name(service));
        var item = target.Inspect(service, raw);
        Need(string.Equals(item.WorkingDirectory, root, StringComparison.OrdinalIgnoreCase) &&
            item.Health == (service == Service.Frontend ? Health.Unknown : Health.Healthy), "Check Staging services and checkout.");
        return (item.Id, Field(Json(raw)[0], "Image"));
    }

    private string Live() => string.Join("|", Enum.GetValues<Service>().Select(s => Inspect(current, s).Id));

    internal Task Maintain(Care action, string? backup, string? sandbox, bool keep, string? approval)
    {
        MaintenancePolicy.Validate(action, backup, approval, sandbox, keep);
        return gate(_ =>
        {
            Check();
            var plans = new List<(string Label, string Evidence, Action Apply)>();
            switch (action)
            {
                case Care.Backup:
                    var ids = Live();
                    plans.Add(("Create and validate a Staging database and uploads backup.", ids, () =>
                    {
                        Need(Live() == ids);
                        Backup();
                    }
                    ));
                    break;
                case Care.Images:
                case Care.Backups:
                    Retention(action, plans);
                    break;
                case Care.Verify:
                case Care.RemoveSandbox:
                case Care.Sandboxes:
                    Recovery(action, backup!, sandbox, keep, plans);
                    break;
                default: throw new InvalidDataException();
            }
            var token = Hash(JsonSerializer.Serialize(new
            {
                action,
                current,
                backup,
                sandbox,
                keep,
                items = plans.Select(p => new { p.Label, p.Evidence })
            }));
            if (approval == null)
            {
                foreach (var plan in plans) report("Plan " + plan.Label);
                if (plans.Count > 0) report("Review " + token);
            }
            else
            {
                Need(plans.Count > 0 && approval == token, "Plan changed. Preview again.");
                foreach (var plan in plans) { Check(); plan.Apply(); }
            }
            return Task.CompletedTask;
        });
    }

    private string Backup()
    {
        Space();
        Safe(Path.GetDirectoryName(Copies)!);
        Directory.CreateDirectory(Copies);
        Safe(Copies);
        Compose(current, "config", "--quiet");
        var db = Inspect(current, Service.Database).Id;
        Inspect(current, Service.Api);
        var folder = Path.Combine(Copies, DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss-fff", System.Globalization.CultureInfo.InvariantCulture));
        Need(!Path.Exists(folder));
        Directory.CreateDirectory(folder);
        Safe(folder);
        var temp = $"/tmp/rms-{Guid.NewGuid():N}.dump";
        void Copy(string container, string from, string name)
        {
            var target = Path.Combine(folder, name);
            Run("cp", container + ":" + from, target);
            Safe(target);
            Need(Digest(target) == Run("exec", container, "sha256sum", from).Split(' ')[0].ToUpperInvariant());
        }
        try
        {
            Run("exec", db, "sh", "-c", "exec pg_dump -U \"$POSTGRES_USER\" -d \"$POSTGRES_DB\" -Fc -f \"$1\"", "sh", temp);
            Run("exec", db, "pg_restore", "--list", temp);
            Copy(db, temp, Files[0]);
        }
        finally { Run("exec", db, "rm", "-f", temp); }
        Need(Inspect(current, Service.Database).Id == db);
        Inspect(current, Service.Api);
        // Staging Compose already pulls the database image, so a fresh developer PC has it.
        var helper = Id(Run("create", "--pull=never", "--network", "none", "--entrypoint", "sleep", "--mount",
            "type=volume,source=rms-staging_staging_restaurant_uploads,target=/files,readonly", Lifecycle.HelperImage, "3600"));
        try
        {
            Run("start", helper);
            Run("exec", helper, "tar", "-czf", "/tmp/uploads.tgz", "-C", "/files", ".");
            Run("exec", helper, "gzip", "-t", "/tmp/uploads.tgz");
            Copy(helper, "/tmp/uploads.tgz", Files[1]);
        }
        finally { Run("rm", "-f", helper); }
        File.WriteAllText(Path.Combine(folder, Files[2]), Compose(current, "images"));
        VerifyFolder(folder);
        report("Validated backup: " + folder);
        return folder;
    }

    internal static string VerifyFolder(string folder)
    {
        Safe(folder);
        var entries = Directory.GetFileSystemEntries(folder);
        Need(entries.Length == 3, "Unexpected backup contents.");
        foreach (var name in Files)
        {
            var path = Path.Combine(folder, name);
            Safe(path);
            Need(new FileInfo(path).Length > 0);
        }
        var names = Lines(File.ReadAllText(Path.Combine(folder, Files[2]))).Select(l => Regex.Split(l.Trim(), @"\s+")[0]).ToArray();
        foreach (var service in new[] { "db", "api", "client" }) Need(names.Contains($"rms-staging-{service}-1"), "Invalid Staging backup metadata.");
        Lifecycle.CheckArchive(Path.Combine(folder, Files[1]));
        return string.Join("|", Files.Select(n => Digest(Path.Combine(folder, n))));
    }
}
