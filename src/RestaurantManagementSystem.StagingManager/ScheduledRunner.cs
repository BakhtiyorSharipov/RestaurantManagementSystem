using RestaurantManagementSystem.Manager.Core;
using RestaurantManagementSystem.Operations.Core;
using System.Globalization;

namespace Rms.Staging;

internal static class ScheduledRunner
{
    internal static async Task<int> Run(string[] args)
    {
        try
        {
            var plan = NativeJob.Parse(args);
            var root = Environment.CurrentDirectory;
            OperationsPolicy.CheckRoot(root);
            var tasks = new WindowsTasks(root);
            tasks.VerifyRunning(plan);
            if (plan.Id == Job.Staging)
            {
                var version = Dashboard.Version(root);
                var records = Records.Read(version);
                if (records.Pending || records.Commit == null) return 2;
                var build = await Operations.Latest();
                if (!build.Ready || records.Blocks(build) || build.Sha == records.Commit) return 0;
                var stage = Operations.Create(root, version, _ => { });
                var token = await stage.ReleaseAsync(null, build, null, Operations.Latest);
                tasks.VerifyRunning(plan);
                await stage.ReleaseAsync(null, build, token, Operations.Latest);
                return 0;
            }

            async Task Cleanup(Care action)
            {
                var preview = new List<string>();
                var stage = Operations.Create(root, Dashboard.Version(root), preview.Add);
                await stage.Maintain(action, null, null, false, null);
                if (!preview.Any(x => x.StartsWith("Plan ", StringComparison.Ordinal))) return;
                var token = preview.Single(x => x.StartsWith("Review ", StringComparison.Ordinal))[7..];
                tasks.VerifyRunning(plan);
                await stage.Maintain(action, null, null, false, token);
            }

            if (plan.Options != "Staging")
            {
                const string storage = @"D:\RMS";
                var site = AgentRegistration.ReadRelease(root, storage);
                await MaintenanceGate.RunAsync(site, _ =>
                {
                    tasks.VerifyRunning(plan);
                    var cli = DockerPaths.Current().Cli ?? throw new FileNotFoundException();
                    var lifecycle = new Lifecycle(root, storage, new LocalCommands(cli, root), Console.WriteLine);
                    if (plan.Id == Job.Images) lifecycle.RetainImages(site.Version);
                    else lifecycle.ScheduledBackup(TimeOnly.ParseExact(plan.Options[..5], "HH:mm", CultureInfo.InvariantCulture),
                        plan.Options.EndsWith("-Rotate", StringComparison.Ordinal)
                            ? () => Cleanup(Care.Backups).GetAwaiter().GetResult() : null);
                    return Task.CompletedTask;
                });
            }
            if (plan.Options is "Staging" or "Both") await Cleanup(Care.Images);
            return 0;
        }
        catch (InvalidDataException) { return 2; }
        catch { return 1; }
    }
}
