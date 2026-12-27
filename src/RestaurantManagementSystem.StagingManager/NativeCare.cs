using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using RestaurantManagementSystem.Operations.Core;

namespace Rms.Staging;

internal static class NativeCare
{
    internal static IEnumerable<string> Storage(string usage, string images, IEnumerable<(string Drive,long Free)> drives)
    {
        foreach (var (drive,free) in drives)
            yield return $"{drive}   {free / 1073741824d:F2} GiB free   " +
                (free < 10L << 30 ? "Deployment blocked" : free < 15L << 30 ? "Low headroom" : "OK");
        foreach (var row in usage.Split('\n',StringSplitOptions.TrimEntries))
        {
            var m = Regex.Match(row,@"\A([a-zA-Z ]+)\|([0-9.a-zA-Z ]+)\|([0-9.a-zA-Z ()%]+)\z");
            if (m.Success) yield return $"Engine  {m.Groups[1]}   {m.Groups[2]}   reclaimable {m.Groups[3]}";
        }
        foreach (var row in images.Split('\n',StringSplitOptions.TrimEntries))
        {
            var m = Regex.Match(row,@"\A(rms-(?:api|client)-staging:[0-9]+\.[0-9]+\.[0-9]+)\|([0-9.a-zA-Z ]+)\|([a-f0-9]+)\z");
            if (m.Success) yield return $"Image   {m.Groups[1]}   {m.Groups[2]}   {m.Groups[3]}";
        }
    }

    internal static string Review(Care action, string version, IReadOnlyList<Container> items, Action<string> report)
    {
        if (action is not (Care.Restart or Care.Recover) || items.Count != 3 ||
            items.Any(i => i.Health is Health.Restarting or Health.Paused or Health.Unreachable))
            throw new InvalidDataException("Unexpected Staging state. Refresh first.");
        if (action == Care.Restart)
        {
            if (items.Any(i => i.Health == Health.Stopped)) throw new InvalidDataException("Recover stopped services first.");
            report("Plan Restart Staging API and frontend only. Brief downtime.");
        }
        else
            for (int i = 0; i < items.Count; i++)
                if (items[i].Health == Health.Stopped)
                    report($"Plan Start stopped Staging {(Service)i}");
        var identity = $"{action}|{version}|" + string.Join("|",items.Select(i => $"{i.Id}:{i.Health}"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
    }

    internal static Task Run(string root, string version, Care action, string? approval,
        IServiceControl docker, Action check, Action<string> report)
    {
        var site = new Restaurant(Deployment.Staging,version);
        return MaintenanceGate.RunAsync(site,async ct =>
        {
            check();
            if (await docker.PlatformAsync(ct) != "linux/amd64") throw new OperationFailure(Failure.Platform);
            var control = new ServiceControl(site,root,docker);
            var items = new List<Container>();
            foreach (var service in Enum.GetValues<Service>()) items.Add(await control.ReadAsync(service,ct));
            var changes = new List<string>();
            var token = Review(action,version,items,changes.Add);
            if (approval == null)
            {
                foreach (var line in changes) report(line);
                report("Review " + token);
                return;
            }
            if (changes.Count == 0 || approval != token) throw new InvalidDataException("Staging changed. Preview again.");
            await control.RestoreAsync(action == Care.Restart,check,ct,items);
            report("Staging database, API and frontend ready.");
        });
    }
}
