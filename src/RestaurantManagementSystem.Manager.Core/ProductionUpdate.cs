using RestaurantManagementSystem.Operations.Core;
using System.Security.Cryptography;

namespace RestaurantManagementSystem.Manager.Core;

public enum UpdateOutcome { Changed, Cancelled, Failed, RolledBack, Installed }

public sealed class ProductionUpdate(ReleaseClient client)
{
    // Verify again at the point of use. A replacement release needs a new user check.
    public async Task<UpdateOutcome> RunAsync(string root, Version installed, ReleaseCheck selected,
        Func<string, Version, Version, string, string, Task<UpdateOutcome>> deploy)
    {
        if (selected.State != ReleaseState.VerifiedNewer || selected.ManifestBytes is null ||
            ReleasePolicy.InstalledVersion(root) != installed) return UpdateOutcome.Changed;

        var fresh = await client.CheckAsync(installed);
        if (fresh.State != ReleaseState.VerifiedNewer || fresh.Latest is null ||
            fresh.Latest != selected.Latest || fresh.ManifestBytes is not { } bytes ||
            !bytes.SequenceEqual(selected.ManifestBytes) || ReleasePolicy.InstalledVersion(root) != installed)
            return UpdateOutcome.Changed;

        var path = Path.Combine(Path.GetTempPath(), $"rms-{Guid.NewGuid():N}.json");
        // Deny replacement and writes throughout the native deployment.
        var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            await using (file) { await file.WriteAsync(bytes); }
            using var locked = File.OpenRead(path);
            var digest = Convert.ToHexStringLower(SHA256.HashData(bytes));
            var result = await deploy(root, installed, fresh.Latest, path, digest);
            return result == UpdateOutcome.Installed && ReleasePolicy.InstalledVersion(root) != fresh.Latest
                ? UpdateOutcome.Failed : result;
        }
        finally
        {
            File.Delete(path);
        }
    }
}

public sealed class WindowsDeployer(IProgress<string> progress, Func<Version, Version, bool> approve)
{
    public async Task<UpdateOutcome> RunAsync(string root, Version from, Version to, string path, string digest)
    {
        var bytes = await File.ReadAllBytesAsync(path);
        ReleasePolicy.MatchDigest(bytes, digest);
        var plan = ReleasePlan.Parse(bytes);
        if (plan.Version != to.ToString() || to <= from || ReleasePolicy.InstalledVersion(root) != from)
            return UpdateOutcome.Changed;
        if (!approve(from, to)) return UpdateOutcome.Cancelled;
        var result = UpdateOutcome.Failed;
        await MaintenanceGate.RunAsync(new Restaurant(Deployment.Production, from.ToString()), _ =>
        {
            var ops = KitMaintenance.Operations(root, progress.Report);
            result = ops.Deploy(from.ToString(), to.ToString(), plan) ? UpdateOutcome.Installed : UpdateOutcome.RolledBack;
            return Task.CompletedTask;
        });
        return result;
    }
}
