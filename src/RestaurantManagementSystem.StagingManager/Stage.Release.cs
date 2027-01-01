using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using RestaurantManagementSystem.Operations.Core;

namespace Rms.Staging;

internal sealed partial class Stage
{
    internal static string Pinned(string service, string manifest)
    {
        var digest = Regex.Matches(manifest, @"(?m)^Digest:[ \t]+(sha256:[a-f0-9]{64})[ \t]*\r?$");
        Need(Apps.Contains(service) && digest.Count == 1 && Regex.IsMatch(manifest, @"Platform:\s+linux/amd64\b"),
            "Missing or ambiguous Linux image manifest.");
        return $"ghcr.io/bakhtiyorsharipov/rms-{service}@" + digest[0].Groups[1].Value;
    }

    internal static string Next(string version)
    {
        Need(OperationsPolicy.Version(version));
        var parsed = Version.Parse(version);
        return new Version(parsed.Major, parsed.Minor, checked(parsed.Build + 1)).ToString();
    }

    private string Allocate(string sha)
    {
        var next = Next(current);
        while (Path.Exists(Receipt(next)))
        {
            var skipped = Release(next);
            Need(Field(skipped, "previous") == current);
            var commit = Field(skipped, "commit");
            Rejection(next, current, commit);
            Need(commit != sha, "This commit was rolled back. Wait for a new master build.");
            next = Next(next);
        }
        return next;
    }

    private string History(string db) => Run("exec", db, "sh", "-c",
        "exec psql -XqAt -v ON_ERROR_STOP=1 -U \"$POSTGRES_USER\" -d \"$POSTGRES_DB\" -c \"$1\"", "sh", HistorySql);

    private void VerifyLive(string version, string db, Dictionary<string, string> images)
    {
        Need(Inspect(version, Service.Database).Id == db &&
            Inspect(version, Service.Api).Image == images["api"] &&
            Inspect(version, Service.Frontend).Image == images["client"], "Running Staging images changed.");
        Need(ready(site.Frontend), "Staging frontend unavailable.");
    }

    private static bool Probe(Uri endpoint)
    {
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
        { Timeout = TimeSpan.FromSeconds(4) };
        for (int i = 0; i < 15; i++)
        {
            try
            {
                using var response = http.GetAsync(endpoint, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
                if ((int)response.StatusCode == 200) return true;
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { }
            Thread.Sleep(1000);
        }
        return false;
    }

    private void Switch(string version, string db, Dictionary<string, string> images)
    {
        OperationsPolicy.VerifiedHash(Source, "docker-compose.staging.yml");
        Need(Apps.All(app => Image(Tag(app, version)) == images[app]));
        Compose(version, "up", "-d", "--no-deps", "--no-build", "--pull", "never", "--wait", "--wait-timeout", "150", "api", "client");
        VerifyLive(version, db, images);
    }

    private static void Save(string path, object receipt, bool replace = false)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N");
        using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(file, receipt);
            file.Flush(true);
        }
        File.Move(temp, path, replace);
    }

    internal static string ChangeVersion(string text, string before, string after)
    {
        Need(OperationsPolicy.Version(before) && OperationsPolicy.Version(after));
        var lines = Regex.Matches(text, @"(?m)^RMS_VERSION=[^\r\n]*");
        Need(lines.Count == 1 && lines[0].Value == "RMS_VERSION=" + before);
        return text.Remove(lines[0].Index, lines[0].Length).Insert(lines[0].Index, "RMS_VERSION=" + after);
    }

    internal async Task<string> ReleaseAsync(string? rollback, BuildInfo? build, string? approval, Func<Task<BuildInfo>> latest)
    {
        var token = "";
        await gate(async _ =>
        {
            Check();
            if (approval == null)
            {
                await Execute();
                return;
            }
            var log = Path.Combine(Logs, DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + ".log");
            if (Path.Exists(log)) Safe(log);
            using var writer = new StreamWriter(new FileStream(log, FileMode.Append, FileAccess.Write, FileShare.ReadWrite)) { AutoFlush = true };
            writer.WriteLine($"Start time: {DateTime.Now:yyyyMMddHHmmss}");
            try { await Execute(writer); }
            catch (Exception error) { writer.WriteLine(OperationsPolicy.FailureLine(error)); throw; }
            finally { writer.WriteLine($"End time: {DateTime.Now:yyyyMMddHHmmss}"); }
        });
        return token;

        async Task Execute(StreamWriter? writer = null)
        {
            void Progress(string line)
            {
                report(line);
                writer?.WriteLine(line);
            }
            Space();
            var source = Release(current);
            var receiptDigest = Digest(Receipt(current));
            var reverting = rollback != null;
            var sha = Field(source, "commit");
            if (reverting)
                Need(rollback == Field(source, "previous") && !Path.Exists(Receipt(current, true)), "Rollback target differs.");
            else
            {
                Need(build is { Ready: true } && BuildInfo.ValidSha(build.Sha) && build.Sha != sha && build == await latest(), "Master or CI changed.");
                sha = build!.Sha;
            }
            var target = rollback ?? Allocate(sha);
            Need(Version.Parse(Run("compose", "version", "--short").TrimStart('v').Split('-')[0]) >= new Version(2, 20),
                "Docker Compose 2.20 or newer is required.");
            var destination = reverting ? Receipt(current, true) : Receipt(target);
            var previousImages = Pair(current);
            Match(source, "images", previousImages);
            var db = Inspect(current, Service.Database).Id;
            VerifyLive(current, db, previousImages);
            var before = History(db);
            var config = Digest(Env);
            var schema = Schema();
            Need(before.Length > 0 && (schema == before || schema.StartsWith(before + "\n", StringComparison.Ordinal)),
                "Migration history differs from the checkout.");
            Compose(target, "config", "--quiet");
            var references = new Dictionary<string, string>();
            var images = new Dictionary<string, string>();
            if (reverting)
            {
                Need(Field(source, "migrationsBefore").ReplaceLineEndings("\n") == before &&
                    Field(source, "migrationsAfter").ReplaceLineEndings("\n") == before, "Rollback blocked by migration history.");
                images = Pair(target);
                Match(source, "previousImages", images);
            }
            else foreach (var app in Apps)
            {
                Need(Run("image", "ls", "--no-trunc", "-q", Tag(app, target)) == "", "Local tag already exists.");
                references[app] = Pinned(app, Run("buildx", "imagetools", "inspect", $"ghcr.io/bakhtiyorsharipov/rms-{app}:sha-{sha}"));
            }
            token = Hash(JsonSerializer.Serialize(new { current, target, sha, reverting, receiptDigest, config, before, schema, previousImages, images, references, ids = Live() }));
            Progress($"Staging {current} -> {target}" + (reverting ? " (rollback)" : " from master " + sha));
            if (approval == null) return;
            Need(token == approval, "Release plan changed. Preview again.");
            if (!reverting)
            {
                foreach (var app in Apps)
                {
                    Progress("Pulling Staging " + app);
                    var reference = references[app];
                    Run("pull", "--platform", "linux/amd64", reference);
                    var image = Json(Run("image", "inspect", reference))[0];
                    var labels = image.GetProperty("Config").GetProperty("Labels");
                    Need(Field(labels, "org.opencontainers.image.revision") == sha &&
                        Field(labels, "org.opencontainers.image.source") == "https://github.com/" + BuildInfo.Repo &&
                        Field(image, "Os") == "linux" && Field(image, "Architecture") == "amd64");
                    images[app] = Image(reference);
                    Need(Field(image, "Id") == images[app]);
                    RestaurantManagementSystem.Operations.Core.PulledImages.RecordPull(Logs, images[app], DateTimeOffset.UtcNow);
                }
                Need(build == await latest(), "Master changed during download.");
            }
            Check();
            Space();
            Progress("[1/5] Creating mandatory backup");
            var backup = Backup();
            Progress("[2/5] Verifying prepared local images");
            Check();
            Space();
            VerifyLive(current, db, previousImages);
            Need(!Path.Exists(destination) && Digest(Receipt(current)) == receiptDigest && Digest(Env) == config && History(db) == before && Schema() == schema);
            if (!reverting) Need(build == await latest(), "Master changed during backup.");
            Save(Pending, new { commit = sha, version = target, previous = current, references, images, backup, rollback = reverting });
            if (!reverting)
                foreach (var app in Apps)
                {
                    Need(Run("image", "ls", "--no-trunc", "-q", Tag(app, target)) == "");
                    Run("tag", references[app], Tag(app, target));
                }
            Need(Apps.All(app => Image(Tag(app, target)) == images[app]));
            OperationsPolicy.VerifiedHash(Source, "docker-compose.staging.yml");
            Need(Digest(Env) == config && History(db) == before);
            Progress(reverting ? "[3/5] Skipping migrations for rollback" : "[3/5] Running EF migration bundle");
            if (!reverting) Compose(target, "run", "--rm", "--no-deps", "-T", "--pull", "never", "--entrypoint", "/app/efbundle", "api");
            var after = History(db);
            Need(after == (reverting ? before : schema), "Migration state uncertain. Inspect pending deployment.");
            Progress("[4/5] Switching and verifying application containers");
            try
            {
                Need(Digest(Env) == config);
                Switch(target, db, images);
                Need(History(db) == after && Digest(Env) == config);
                Progress("[5/5] Recording verified release");
                if (reverting)
                    Save(Pending, new { environment = "Staging", from = current, to = target, rejectedCommit = sha, images, previousImages, backup, migrations = before }, true);
                else
                    Save(Pending, new
                    {
                        environment = "Staging",
                        commit = sha,
                        version = target,
                        previous = current,
                        references,
                        images,
                        previousImages,
                        backup,
                        migrationsBefore = before,
                        migrationsAfter = after
                    }, true);
                var next = Env + "." + Guid.NewGuid().ToString("N");
                try
                {
                    File.Copy(Env, next, false);
                    File.WriteAllText(next, ChangeVersion(File.ReadAllText(Env), current, target));
                    Need(Digest(Env) == config);
                    File.Replace(next, Env, null);
                }
                finally { if (File.Exists(next)) File.Delete(next); }
            }
            catch
            {
                if (Digest(Env) == config && History(db) == before)
                {
                    Switch(current, db, previousImages);
                    Progress("Application rolled back automatically. Inspect pending deployment.");
                }
                throw;
            }
            File.Move(Pending, destination);
            Progress("Staging deployment verified: " + target);
        }
    }
}
