using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace RestaurantManagementSystem.Operations.Core;

// Public release metadata. Never add backup paths, previous images or other local details.
public sealed record ReleaseManifest(string Version, string Commit, string Api, string Client, string[] Migrations)
{
    public string Reference(string service) => service switch
    {
        "api" => Api,
        "client" => Client,
        _ => throw new ArgumentOutOfRangeException(nameof(service))
    };

    public string ToJson() => new JsonObject
    {
        ["version"] = Version,
        ["commit"] = Commit,
        ["references"] = new JsonObject { ["api"] = Api, ["client"] = Client },
        ["migrations"] = new JsonArray([.. Migrations.Select(id => JsonValue.Create(id))])
    }.ToJsonString(new JsonSerializerOptions { WriteIndented = true });

    public static ReleaseManifest Parse(string json)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowDuplicateProperties = false });
        var root = doc.RootElement;
        string Text(JsonElement e, string name) => e.GetProperty(name).GetString() ?? "";
        var refs = root.GetProperty("references");
        var manifest = new ReleaseManifest(Text(root, "version"), Text(root, "commit"), Text(refs, "api"), Text(refs, "client"),
            [.. root.GetProperty("migrations").EnumerateArray().Select(x => x.GetString() ?? "")]);
        if (!ReleasePromotion.Version.IsMatch(manifest.Version) || !Regex.IsMatch(manifest.Commit, @"\A[a-f0-9]{40}\z") ||
            ReleasePromotion.Digest("api", manifest.Api) == null || ReleasePromotion.Digest("client", manifest.Client) == null ||
            manifest.Migrations.Length == 0 || manifest.Migrations.Any(id => !ReleasePromotion.MigrationId.IsMatch(id)))
            throw new InvalidDataException("Invalid release manifest.");
        return manifest;
    }
}

// Shared by the Staging PC (promotion line) and the protected Production workflow (manifest and kit).
public static class ReleasePromotion
{
    public const string Repo = "BakhtiyorSharipov/RestaurantManagementSystem";
    public const string MigrationsPath = "src/RestaurantManagementSystem.Infrastructure/Migrations";
    // The initial managed Production version predates public release tags.
    private const string Baseline = "v1.0.7";
    private const string Number = "(?:0|[1-9][0-9]{0,8})";
    internal static readonly Regex Version = new($@"\A{Number}\.{Number}\.{Number}\z");
    internal static readonly Regex MigrationId = new(@"\A[0-9]{14}_[A-Za-z0-9_]+\z");
    private static readonly Regex Line = new(
        $@"\ARMS-STAGING ({Number}\.{Number}\.{Number}) ([a-f0-9]{{40}}) (sha256:[a-f0-9]{{64}}) (sha256:[a-f0-9]{{64}})\z");

    public static string[] Migrations(string root)
    {
        var ids = new DirectoryInfo(Path.Combine(root, MigrationsPath)).EnumerateFiles()
            .Select(f => f.Name).Where(n => Regex.IsMatch(n, @"\A\d{14}_[A-Za-z0-9_]+\.cs\z"))
            .Select(n => n[..^3]).Order(StringComparer.Ordinal).ToArray();
        return ids.Length > 0 ? ids : throw new InvalidDataException("No EF migrations found.");
    }

    internal static string? Digest(string service, string? reference)
    {
        var match = Regex.Match(reference ?? "", $@"\Aghcr\.io/bakhtiyorsharipov/rms-{service}@(sha256:[a-f0-9]{{64}})\z");
        return match.Success ? match.Groups[1].Value : null;
    }

    private static string? Text(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;

    // Receipts store migration history as text. Accept an array as well for forward compatibility.
    private static string? History(JsonElement receipt, string name)
    {
        if (!receipt.TryGetProperty(name, out var value)) return null;
        return value.ValueKind switch
        {
            JsonValueKind.String => string.Join("\n", (value.GetString() ?? "").ReplaceLineEndings("\n").Split('\n')),
            JsonValueKind.Array => string.Join("\n", value.EnumerateArray().Select(x => x.GetString())),
            _ => null
        };
    }

    public static string PromotionLine(JsonElement receipt, string version, string commit, string[] migrations)
    {
        var after = History(receipt, "migrationsAfter");
        if (Text(receipt, "environment") != "Staging" || Text(receipt, "version") != version ||
            Text(receipt, "commit") != commit || string.IsNullOrEmpty(Text(receipt, "backup")) ||
            string.IsNullOrEmpty(after) || after != string.Join("\n", migrations))
            throw new InvalidDataException("Staging receipt, checked-out commit or EF migration history does not match.");
        var fields = new List<string> { "RMS-STAGING", version, commit };
        receipt.TryGetProperty("references", out var refs);
        foreach (var service in new[] { "api", "client" })
            fields.Add(Digest(service, Text(refs, service)) ?? throw new InvalidDataException($"Invalid Staging {service} digest."));
        var line = string.Join(' ', fields);
        return Line.IsMatch(line) ? line : throw new InvalidDataException("Invalid Staging version.");
    }

    public static string PullRequestUrl(string version, string line) =>
        $"https://github.com/{Repo}/compare/production...master?quick_pull=1&title=Release%20v{version}&body=" +
        Uri.EscapeDataString(line);

    public static ReleaseManifest Manifest(JsonElement pull, string repo, string[] migrations, IEnumerable<string> tags)
    {
        JsonElement Child(JsonElement e, string name) =>
            e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var value) ? value : default;
        var head = Child(pull, "head");
        if (Text(Child(pull, "base"), "ref") != "production" || Text(head, "ref") != "master" ||
            Text(Child(head, "repo"), "full_name") != repo || repo != Repo)
            throw new InvalidDataException("Only a same-repository master to production PR can promote images.");
        var lines = (Text(pull, "body") ?? "").ReplaceLineEndings("\n").Split('\n')
            .Where(l => Regex.IsMatch(l, @"^RMS-STAGING\b", RegexOptions.IgnoreCase)).ToArray();
        var match = lines.Length == 1 ? Line.Match(lines[0]) : Match.Empty;
        if (!match.Success) throw new InvalidDataException("Expected one exact RMS-STAGING line from the Staging PC.");
        var (version, commit, api, client) = (match.Groups[1].Value, match.Groups[2].Value, match.Groups[3].Value, match.Groups[4].Value);
        if (commit != Text(head, "sha") || api == client) throw new InvalidDataException("Stale commit or repeated image digest.");
        foreach (var tag in tags.Prepend(Baseline))
        {
            var published = Regex.Match(tag, @"\Av(\d+\.\d+\.\d+)\z");
            if (published.Success && System.Version.Parse(version) <= System.Version.Parse(published.Groups[1].Value))
                throw new InvalidDataException($"Release {version} must be newer than {tag}.");
        }
        return new(version, commit, $"ghcr.io/bakhtiyorsharipov/rms-api@{api}",
            $"ghcr.io/bakhtiyorsharipov/rms-client@{client}", migrations);
    }

    // Accepts both `docker image inspect` and `buildx imagetools --format {{json .Image}}` casing.
    public static void AssertImage(JsonElement metadata, string service, string commit)
    {
        static JsonElement Get(JsonElement e, string name)
        {
            if (e.ValueKind != JsonValueKind.Object) return default;
            foreach (var p in e.EnumerateObject())
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) return p.Value;
            return default;
        }
        static string? Str(JsonElement e) => e.ValueKind == JsonValueKind.String ? e.GetString() : null;
        if (Get(metadata, "linux/amd64").ValueKind == JsonValueKind.Object) metadata = Get(metadata, "linux/amd64");
        var labels = Get(Get(metadata, "config"), "Labels");
        if (Str(Get(metadata, "os")) != "linux" || Str(Get(metadata, "architecture")) != "amd64" ||
            Str(Get(labels, "org.opencontainers.image.source")) != "https://github.com/" + Repo ||
            Str(Get(labels, "org.opencontainers.image.revision")) != commit)
            throw new InvalidDataException($"Unexpected {service} platform, source or commit.");
    }

    public static string RegistryDigest(string inspect)
    {
        var digests = inspect.ReplaceLineEndings("\n").Split('\n')
            .Select(l => Regex.Match(l, @"\ADigest:\s+(sha256:[a-f0-9]{64})\s*\z")).Where(m => m.Success).ToArray();
        return digests.Length == 1 ? digests[0].Groups[1].Value : throw new InvalidDataException("Expected one registry digest.");
    }
}

// The native-v2 restaurant kit. RestaurantSchedule.ValidateNativeKit is the installer-side check.
public static class ProductionKit
{
    public const string Archive = "RMS-Windows.zip";
    public const string Manifest = "release.json";
    public const string Checksums = "checksums.txt";

    public static IReadOnlyList<string> Files(ReleaseManifest manifest) =>
    [
        "docker-compose.yml", "docs/windows-install.md", "docs/manager.md",
        "scripts/restaurant-release.json", RestaurantSchedule.FormatFile,
        .. manifest.Migrations.Select(id => $"{ReleasePromotion.MigrationsPath}/{id}.cs")
    ];

    public static void Export(string root, string output, ReleaseManifest manifest)
    {
        if (Path.Exists(output)) throw new InvalidDataException("Expected a new package directory.");
        var release = Encoding.UTF8.GetBytes(manifest.ToJson());
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true))
            foreach (var name in Files(manifest))
            {
                var data = name switch
                {
                    "scripts/restaurant-release.json" => release,
                    RestaurantSchedule.FormatFile => "native-v2"u8.ToArray(),
                    // Never package a developer's ignored Production Compose file.
                    "docker-compose.yml" => Read(root, "docker-compose.restaurant.yml"),
                    _ => Read(root, name)
                };
                using var entry = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
                entry.Write(data);
            }
        var archive = buffer.ToArray();
        RestaurantSchedule.ValidateNativeKit(archive);
        Directory.CreateDirectory(output);
        File.WriteAllBytes(Path.Combine(output, Manifest), release);
        File.WriteAllBytes(Path.Combine(output, Archive), archive);
        static string Sum(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));
        // sha256sum and the installed Manager both read LF rows.
        File.WriteAllText(Path.Combine(output, Checksums),
            $"{Sum(release)}  {Manifest}\n{Sum(archive)}  {Archive}\n", Encoding.ASCII);
    }

    private static byte[] Read(string root, string relative)
    {
        var path = root;
        foreach (var part in relative.Split('/'))
        {
            path = Path.Combine(path, part);
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException($"Unexpected kit file {relative}.");
        }
        if (Directory.Exists(path)) throw new InvalidDataException($"Unexpected kit file {relative}.");
        return File.ReadAllBytes(path);
    }
}
