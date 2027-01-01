using System.Text.Json;
using System.Text.RegularExpressions;
using RestaurantManagementSystem.Operations.Core;

namespace Rms.Staging;

internal sealed partial class Stage
{
    private string Receipt(string version, bool rollback = false)
    {
        Need(OperationsPolicy.Version(version));
        return Path.Combine(Logs, (rollback ? "rollback-" : "release-") + version + ".json");
    }

    private static JsonElement Read(string path)
    {
        Safe(path);
        Need(new FileInfo(path).Length < 1024 * 1024);
        return Json(File.ReadAllText(path));
    }

    private JsonElement Release(string version)
    {
        var item = Read(Receipt(version));
        Need(Field(item, "version") == version && BuildInfo.ValidSha(Field(item, "commit")) &&
            Field(item, "environment") == "Staging" && OperationsPolicy.Version(Field(item, "previous")) &&
            Version.Parse(Field(item, "previous")) < Version.Parse(version));
        return item;
    }

    private void Rejection(string version, string previous, string sha)
    {
        var rejected = Read(Receipt(version, true));
        Need(Field(rejected, "environment") == "Staging" && Field(rejected, "from") == version &&
            Field(rejected, "to") == previous && Field(rejected, "rejectedCommit") == sha, "Unverified gap in Staging history.");
    }

    private static string Tag(string service, string version) => $"rms-{service}-staging:{version}";
    private string Image(string tag)
    {
        var image = Run("image", "inspect", "--format", "{{.Id}}", tag);
        Need(Regex.IsMatch(image, @"\Asha256:[a-f0-9]{64}\z"));
        return image;
    }
    private Dictionary<string, string> Pair(string version) => Apps.ToDictionary(s => s, s => Image(Tag(s, version)));
    private static void Match(JsonElement record, string property, Dictionary<string, string> images)
    {
        foreach (var service in Apps)
            Need(Field(record.GetProperty(property), service) == images[service], "Unexpected Staging image identity.");
    }

    internal string BackupPath(string path)
    {
        Need(Path.GetDirectoryName(path) == Copies && MaintenancePolicy.BackupId(Path.GetFileName(path)) &&
            Path.Combine(Copies, Path.GetFileName(path)) == path, "Unexpected Staging backup path.");
        return path;
    }

    private bool Unused(string image) => Run("ps", "-aq", "--filter", "ancestor=" + image) == "";

    private void Retention(Care action, List<(string, string, Action)> plans)
    {
        var active = Release(current);
        var previous = Field(active, "previous");
        var versions = Directory.GetFiles(Logs, "release-*.json")
            .Select(f => Path.GetFileNameWithoutExtension(f)[8..]).OrderByDescending(Version.Parse).ToArray();
        if (versions.First() != current || File.Exists(Receipt(current, true))) return;
        foreach (var v in versions.Where(v => v != current && Version.Parse(v) > Version.Parse(previous)))
        {
            var skipped = Release(v);
            Need(Field(skipped, "previous") == previous);
            Rejection(v, previous, Field(skipped, "commit"));
        }
        void VerifyCurrent()
        {
            var actual = Pair(current);
            Match(active, "images", actual);
            Need(Inspect(current, RestaurantManagementSystem.Operations.Core.Service.Api).Image == actual["api"] &&
                Inspect(current, RestaurantManagementSystem.Operations.Core.Service.Frontend).Image == actual["client"]);
        }
        VerifyCurrent();
        if (action == Care.Backups)
        {
            if (versions.Length <= 2) return;
            var retained = new[] { BackupPath(Field(active, "backup")), BackupPath(Field(Release(previous), "backup")) };
            foreach (var path in retained) VerifyFolder(path);
            var seen = new HashSet<string>(retained);
            Need(seen.Count == 2);
            foreach (var version in versions.Where(v => v != current && v != previous))
            {
                var receipt = Read(Receipt(version));
                // Pre-automation releases have no Staging environment evidence.
                if (!receipt.TryGetProperty("environment", out _)) continue;
                if (Version.Parse(version) >= Version.Parse(previous)) continue;
                var path = BackupPath(Field(Release(version), "backup"));
                Need(seen.Add(path));
                if (!Directory.Exists(path)) continue;
                var evidence = VerifyFolder(path);
                plans.Add((Path.GetFileName(path), evidence, () =>
                {
                    VerifyCurrent();
                    foreach (var kept in retained) VerifyFolder(kept);
                    Need(VerifyFolder(path) == evidence);
                    foreach (var file in Files) File.Delete(Path.Combine(path, file));
                    Directory.Delete(path, false);
                    report("Removed expired Staging backup " + Path.GetFileName(path));
                }
                ));
            }
            return;
        }
        var live = Pair(current);
        var prior = Pair(previous);
        Match(active, "images", live);
        Match(active, "previousImages", prior);
        Live();
        report($"Staging keep {current} and {previous}.");
        // Older releases, and newer ones already proven rejected above: neither can be a rollback target.
        foreach (var version in versions.Where(v => v != current && v != previous))
        {
            var receipt = Read(Receipt(version));
            if (!receipt.TryGetProperty("environment", out _)) continue;
            var recorded = Release(version).GetProperty("images");
            foreach (var app in Apps)
            {
                var tag = Tag(app, version);
                if (Run("image", "ls", "--no-trunc", "-q", tag) == "") continue;
                var id = Image(tag);
                Need(id == Field(recorded, app));
                if (live.ContainsValue(id) || prior.ContainsValue(id) || !Unused(id)) continue;
                plans.Add((tag, id, () =>
                {
                    VerifyCurrent();
                    Match(active, "previousImages", Pair(previous));
                    Need(Image(tag) == id && Unused(id));
                    Run("image", "rm", "--no-prune", tag);
                    report("Removed " + tag);
                    var pulled = PulledImages.Releasable(Run, id);
                    if (pulled.Length > 0 && Unused(id)) PulledImages.Release(Run, id, pulled);
                }
                ));
            }
        }
        // Pulled copies no version tag uses any more: leftovers of expired releases and failed attempts.
        // Tagged images, including local Production ones, are never selected.
        var tagged = plans.Select(p => p.Item2).ToHashSet();
        foreach (var id in PulledImages.Images(Run))
        {
            if (live.ContainsValue(id) || prior.ContainsValue(id) || tagged.Contains(id) || !Unused(id) ||
                PulledImages.Recent(Run, id, DateTimeOffset.UtcNow, Logs)) continue;
            var pulled = PulledImages.Releasable(Run, id);
            if (pulled.Length == 0) continue;
            plans.Add(("unused pulled image " + id[7..19], id + "|" + string.Join(",", pulled), () =>
            {
                VerifyCurrent();
                Match(active, "previousImages", Pair(previous));
                Need(Unused(id));
                PulledImages.Release(Run, id, pulled);
                report("Removed unused pulled image " + id[7..19]);
            }
            ));
        }
    }
}
