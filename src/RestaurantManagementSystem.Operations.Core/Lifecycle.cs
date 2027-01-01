using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RestaurantManagementSystem.Operations.Core;

public interface IDockerCommands
{
    string Run(string[] args, string? version = null, string? input = null);
}

public sealed class LocalCommands(string cli, string folder) : IDockerCommands
{
    internal static bool Retry(string[] args, string error) =>
        (args is ["pull", ..] or ["buildx", "imagetools", "inspect", ..]) &&
        !Regex.IsMatch(error, "denied|unauthorized|forbidden|digest mismatch|manifest unknown|x509|rate limit", RegexOptions.IgnoreCase) &&
        Regex.IsMatch(error, @"connection reset|unexpected EOF|i/o timeout|TLS handshake timeout|context deadline exceeded|temporary failure in name resolution|\b50[0234]\b", RegexOptions.IgnoreCase);

    // One short line of Docker's own error for local logs, with anything resembling a credential removed.
    internal static string Summary(string error)
    {
        var line = error.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Length > 0) ?? "";
        line = Regex.Replace(line, @"(?i)(password|passwd|token|secret|authorization|bearer|apikey)\S*", "$1=[redacted]");
        return line.Length > 240 ? line[..240] : line;
    }

    public string Run(string[] args, string? version = null, string? input = null)
    {
        var start = new ProcessStartInfo(cli)
        {
            WorkingDirectory = folder,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList = { "--context", "desktop-linux" }
        };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        foreach (var key in start.Environment.Keys.ToArray())
            if (key.StartsWith("COMPOSE_", StringComparison.OrdinalIgnoreCase) ||
                key is "DOCKER_HOST" or "DOCKER_CONTEXT" or "DOCKER_DEFAULT_PLATFORM" or "RMS_VERSION" ||
                key.StartsWith("POSTGRES_") || key.StartsWith("INITIAL_ADMIN_") || key.StartsWith("JWT_"))
                start.Environment.Remove(key);
        if (version != null) start.Environment["RMS_VERSION"] = version;
        for (int attempt = 1; ; attempt++)
        {
            using var process = Process.Start(start) ?? throw new IOException();
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            if (input != null) process.StandardInput.WriteLine(input);
            process.StandardInput.Close();
            var timeout = args[0] switch
            {
                "pull" => 1800000,
                "context" or "version" or "inspect" or "ps" or "image" or "network" or "volume" => 30000,
                "compose" when args[1] == "version" => 30000,
                _ => 900000
            };
            if (!process.WaitForExit(timeout))
            {
                process.Kill(true);
                throw new TimeoutException();
            }
            var error = errors.GetAwaiter().GetResult();
            var result = output.GetAwaiter().GetResult().Trim();
            if (process.ExitCode == 0) return result.ReplaceLineEndings("\n");
            if (attempt == 3 || !Retry(args, error))
                throw new IOException($"Docker {args[0]} failed" + (Summary(error) is { Length: > 0 } reason ? ": " + reason : "."));
            Thread.Sleep(TimeSpan.FromSeconds(5 * attempt));
        }
    }
}

public sealed record ReleasePlan(string Version, string Commit, Dictionary<string, string> References, string Schema)
{
    public static ReleasePlan Parse(byte[] bytes)
    {
        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { AllowDuplicateProperties = false });
        var data = document.RootElement;
        string Get(string field) => data.GetProperty(field).GetString() ?? "";
        var refs = new Dictionary<string, string>();
        foreach (var service in new[] { "api", "client" })
        {
            var image = data.GetProperty("references").GetProperty(service).GetString() ?? "";
            if (!Regex.IsMatch(image, $@"\Aghcr\.io/bakhtiyorsharipov/rms-{service}@sha256:[a-f0-9]{{64}}\z"))
                throw new InvalidDataException();
            refs.Add(service, image);
        }
        var ids = data.GetProperty("migrations").EnumerateArray().Select(x => x.GetString() ?? "").ToArray();
        if (ids.Length == 0 || ids.Distinct().Count() != ids.Length ||
            ids.Any(id => !Regex.IsMatch(id, @"\A[0-9]{14}_[A-Za-z0-9_]+\z")) ||
            !Regex.IsMatch(Get("commit"), @"\A[a-f0-9]{40}\z") ||
            !Regex.IsMatch(Get("version"), @"\A[0-9]+\.[0-9]+\.[0-9]+\z")) throw new InvalidDataException();
        return new(Get("version"), Get("commit"), refs, string.Join('\n', ids));
    }

    public void CheckPrefix(string schema)
    {
        if (schema.Length == 0 || (Schema != schema && !Schema.StartsWith(schema + "\n", StringComparison.Ordinal)))
            throw new InvalidDataException("Unexpected migration history.");
    }
}

// Synchronous operations run on the maintenance gate's dedicated worker thread.
public sealed partial class Lifecycle(string root, string storage, IDockerCommands docker, Action<string> report)
{
    private const string Project = "restaurantmanagementsystem";
    private const string Uploads = Project + "_restaurant_uploads";
    private const string Database = Project + "_postgres_data";
    private string Logs => Path.Combine(storage + "-Logs", "Production");
    private string Backups => Path.Combine(storage + "-Backups", "Production");
    private string Env => Path.Combine(root, ".env");
    private string Pending => Path.Combine(Logs, "pending-release.json");
    private string Run(params string[] args) => docker.Run(args);
    private string Compose(string version, params string[] args) => docker.Run([.. Prefix, .. args], version);
    private string[] Prefix => ["compose", "--project-name", Project, "--env-file", Env, "-f", Path.Combine(root, "docker-compose.yml")];
    private static string[] Lines(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidDataException();
    }
    private static JsonElement Json(string text) => JsonSerializer.Deserialize<JsonElement>(text,
        new JsonSerializerOptions { AllowDuplicateProperties = false });
    private static string Id(string value)
    {
        Require(Regex.IsMatch(value, @"\A[a-f0-9]{64}\z"));
        return value;
    }
    internal Action<string> Space { get; init; } = path =>
    {
        var drive = new DriveInfo(Path.GetPathRoot(path)!);
        if (drive.AvailableFreeSpace < 10L << 30) throw new IOException($"Less than 10 GiB free on {drive.Name}");
    };
    internal Action<string?> Probe { get; init; } = Frontend;
    public void Engine()
    {
        Require(Run("context", "inspect", "desktop-linux", "--format", "{{.Endpoints.docker.Host}}") is
            "npipe:////./pipe/dockerDesktopLinuxEngine" or "npipe:////./pipe/docker_engine");
        Require(Run("version", "--format", "{{.Server.Os}}/{{.Server.Arch}}") == "linux/amd64");
        Require(Version.Parse(Run("compose", "version", "--short").TrimStart('v').Split('-')[0]) >= new Version(2, 20));
    }

    private string Sql(string db, string sql) =>
        Run("exec", db, "sh", "-c", "exec psql -XqAt -v ON_ERROR_STOP=1 -U \"$POSTGRES_USER\" -d \"$POSTGRES_DB\" -c \"$1\"", "sh", sql);
    private string History(string db) => Sql(db, """SELECT "MigrationId" FROM public."__EFMigrationsHistory" ORDER BY 1""");
    private string Image(string reference)
    {
        var image = Run("image", "inspect", "--format", "{{.Id}}", reference);
        Require(Regex.IsMatch(image, @"\Asha256:[a-f0-9]{64}\z"));
        return image;
    }
    private Dictionary<string, string> Images(string version) =>
        new() { ["api"] = Image($"rms-api:{version}"), ["client"] = Image($"rms-client:{version}") };

    private string Inspect(string version, Service service, Dictionary<string, string>? images = null)
    {
        var site = new Restaurant(Deployment.Production, version);
        var data = Run("inspect", "--type", "container", site.Name(service));
        var item = site.Inspect(service, data);
        Require(string.Equals(item.WorkingDirectory, root, StringComparison.OrdinalIgnoreCase) &&
            (service == Service.Frontend ? item.Health == Health.Unknown : item.Health == Health.Healthy));
        if (service != Service.Database && images != null)
            Require(Json(data)[0].GetProperty("Image").GetString() == images[service == Service.Api ? "api" : "client"]);
        return item.Id;
    }

    private static void Frontend(string? password)
    {
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
        { BaseAddress = new Uri("http://127.0.0.1:8080"), Timeout = TimeSpan.FromSeconds(10) };
        for (var i = 0; ; i++)
        {
            try
            {
                using var response = http.GetAsync("/").GetAwaiter().GetResult();
                if (response.StatusCode == System.Net.HttpStatusCode.OK) break;
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { }
            if (i >= 14) throw new IOException();
            Thread.Sleep(1000);
        }
        if (password == null) return;
        using var login = http.PostAsJsonAsync("/api/v1.0/authentication/login", new { username = "admin", password }).GetAwaiter().GetResult();
        var data = login.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>().GetAwaiter().GetResult();
        var employee = data.GetProperty("employee");
        Require(!string.IsNullOrEmpty(data.GetProperty("accessToken").GetString()) &&
            employee.GetProperty("username").GetString() == "admin" && employee.GetProperty("role").GetString() == "Admin");
    }

    private Dictionary<string, string> Prepare(ReleasePlan plan, bool download)
    {
        var images = new Dictionary<string, string>();
        foreach (var (service, reference) in plan.References)
        {
            report($"{(download ? "Downloading" : "Checking")} {service} image…");
            if (download) Run("pull", "--platform", "linux/amd64", reference);
            var data = download ? Json(Run("image", "inspect", reference))[0] :
                Json(Run("buildx", "imagetools", "inspect", reference, "--format", "{{json .Image}}"));
            if (data.TryGetProperty("linux/amd64", out var platform)) data = platform;
            JsonElement Field(string key) => data.EnumerateObject().Single(x => x.Name.Equals(key, StringComparison.OrdinalIgnoreCase)).Value;
            var labels = Field("Config").EnumerateObject().Single(x =>
                x.Name.Equals("Labels", StringComparison.OrdinalIgnoreCase)).Value;
            Require(Field("Os").GetString() == "linux" && Field("Architecture").GetString() == "amd64" &&
                labels.GetProperty("org.opencontainers.image.revision").GetString() == plan.Commit &&
                labels.GetProperty("org.opencontainers.image.source").GetString() == "https://github.com/BakhtiyorSharipov/RestaurantManagementSystem");
            if (!download) continue;
            Require(Field("RepoDigests").EnumerateArray().Any(x => x.GetString() == reference));
            images[service] = Image(reference);
            PulledImages.RecordPull(Logs, images[service], DateTimeOffset.UtcNow);
        }
        return images;
    }

    private void Tag(ReleasePlan plan, Dictionary<string, string> images)
    {
        var tags = Lines(Run("image", "ls", "--format", "{{.Repository}}:{{.Tag}}"));
        foreach (var (service, id) in images)
        {
            var tag = $"rms-{service}:{plan.Version}";
            if (tags.Contains(tag)) Require(Image(tag) == id);
            else Run("tag", plan.References[service], tag);
            Require(Image(tag) == id);
        }
    }
}
