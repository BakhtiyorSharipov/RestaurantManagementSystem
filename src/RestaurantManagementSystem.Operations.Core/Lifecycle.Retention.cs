using System.Text.Json;
using System.Text.RegularExpressions;

namespace RestaurantManagementSystem.Operations.Core;

public sealed partial class Lifecycle
{
    // Only run under the Production maintenance gate. Never remove by ID, force, or prune.
    // sweepPulled also removes untagged pulled copies. Only the restaurant Agent passes it: there the
    // Production gate also covers deployments. On a developer PC a Staging deployment may be mid-pull.
    public void RetainImages(string version, bool sweepPulled = false)
    {
        BackupStore.Folder(Logs);
        int removed = 0;
        void Status(string status) => BackupStore.Write(Path.Combine(Logs, "image-retention-status.json"),
            JsonSerializer.Serialize(new { status, removed, scope = "Production", attempts = 1 }), true);
        string Receipt(string v) => Path.Combine(Logs, $"release-{v}.json");
        JsonElement Read(string v)
        {
            BackupStore.Regular(Receipt(v));
            var data = Json(File.ReadAllText(Receipt(v)));
            Require(data.GetProperty("environment").GetString() == "Production" &&
                data.GetProperty("version").GetString() == v);
            return data;
        }
        void Current()
        {
            Require(AgentRegistration.ReadRelease(root, storage).Version == version);
        }

        try
        {
            if (Path.Exists(Pending)) { Status("Pending"); return; }
            Current();
            if (!File.Exists(Receipt(version))) { Status("NoReceipt"); return; }
            var active = Read(version);
            var previous = active.GetProperty("previous").GetString();
            if (string.IsNullOrEmpty(previous)) { Status("NoPrevious"); return; }
            _ = new Restaurant(Deployment.Production, previous);
            Require(Version.Parse(previous) < Version.Parse(version));
            Engine();
            var live = Images(version);
            var db = Inspect(version, Service.Database);
            Live(version, live, db);
            if (live.Keys.Any(k => Run("image", "ls", "--no-trunc", "-q", $"rms-{k}:{previous}") == ""))
            {
                Status("MissingPrevious");
                return;
            }
            var prior = Images(previous);
            void Protect()
            {
                Current();
                Require(Read(version).GetRawText() == active.GetRawText());
                foreach (var key in live.Keys)
                {
                    Require(active.GetProperty("images").GetProperty(key).GetString() == live[key] &&
                        active.GetProperty("previousImages").GetProperty(key).GetString() == prior[key] &&
                        Image($"rms-{key}:{version}") == live[key] && Image($"rms-{key}:{previous}") == prior[key]);
                }
            }
            Protect();
            var plans = new List<(string Tag, string Id)>();
            foreach (var file in Directory.EnumerateFiles(Logs, "release-*.json"))
            {
                var match = Regex.Match(Path.GetFileName(file), @"\Arelease-([0-9]+\.[0-9]+\.[0-9]+)\.json\z");
                if (!match.Success) continue;
                var v = match.Groups[1].Value;
                // Keep the running pair and every newer version, except releases already rolled back from:
                // their rollback receipt proves they were rejected and they can never be the rollback target.
                if (v == version || v == previous) continue;
                if (Version.Parse(v) > Version.Parse(previous) && !File.Exists(Path.Combine(Logs, $"rollback-{v}.json"))) continue;
                var record = Read(v);
                foreach (var app in live.Keys)
                {
                    var tag = $"rms-{app}:{v}";
                    if (Run("image", "ls", "--no-trunc", "-q", tag) == "") continue;
                    var id = Image(tag);
                    Require(id == record.GetProperty("images").GetProperty(app).GetString());
                    if (live.ContainsValue(id) || prior.ContainsValue(id) || !Unused(id)) continue;
                    plans.Add((tag, id));
                }
            }
            foreach (var (tag, id) in plans)
            {
                Protect();
                Require(Image(tag) == id && Unused(id));
                Run("image", "rm", "--no-prune", tag);
                removed++;
                var pulled = PulledImages.Releasable(Run, id);
                if (pulled.Length > 0 && Unused(id)) removed += PulledImages.Release(Run, id, pulled);
            }
            if (sweepPulled)
            {
                var keep = live.Values.Concat(prior.Values).Concat(plans.Select(p => p.Id)).ToHashSet();
                foreach (var id in PulledImages.Images(Run))
                {
                    if (keep.Contains(id) || !Unused(id) || PulledImages.Recent(Run, id, DateTimeOffset.UtcNow, Logs)) continue;
                    var pulled = PulledImages.Releasable(Run, id);
                    if (pulled.Length == 0) continue;
                    Protect();
                    Require(Unused(id));
                    removed += PulledImages.Release(Run, id, pulled);
                }
            }
            Status("Verified");
        }
        catch { Status("Failed"); throw; }
    }

    private bool Unused(string id) => Run("ps", "-aq", "--filter", "ancestor=" + id) == "";
}
