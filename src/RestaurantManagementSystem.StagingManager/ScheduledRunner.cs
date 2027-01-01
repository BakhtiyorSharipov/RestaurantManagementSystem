using RestaurantManagementSystem.Manager.Core;
using RestaurantManagementSystem.Operations.Core;
using System.Globalization;

namespace Rms.Staging;

internal static class ScheduledRunner
{
    internal static async Task<int> Run(string[] args)
    {
        Job? verified = null;
        var outcome = "Failed. Check Docker and maintenance logs.";
        try
        {
            var plan = NativeJob.Parse(args);
            var root = Environment.CurrentDirectory;

            var tasks = new WindowsTasks(root);
            tasks.VerifyRunning(plan);
            verified = plan.Id;
            // Backups and retention keep running while a feature branch is checked out.
            if (plan.Id != Job.Staging) OperationsPolicy.CheckWorkspace(root);
            if (plan.Id == Job.Staging)
            {
                var version = Dashboard.Version(root);
                var records = Records.Read(version);
                if (records.Pending || records.Commit == null)
                {
                    outcome = "Check pending release and deployment records.";
                    return 2;
                }
                var build = await Operations.Latest();
                // Compare only when a new build is due, to stay within anonymous GitHub API limits.
                if (build.Ready && !records.Blocks(build) && build.Sha != records.Commit && ManagerUpdate.Automatic(root) &&
                    await Operations.ManagerChanged(ManagerUpdate.Revision(Environment.ProcessPath!), build.Sha))
                {
                    try
                    {
                        if (ManagerUpdate.Begin(root, build, false))
                        {
                            outcome = "Manager update requested. Deployment will continue on the next poll.";
                            return 0;
                        }
                    }
                    catch (Exception)
                    {
                        // An optional update must not prevent the existing verified runner from deploying.
                        try { RunHistory.Record(RunHistory.DirectoryPath, plan.Id, "Manager update unavailable. Check folder access.", DateTimeOffset.Now); }
                        catch { }
                    }
                }
                if (!build.Ready || records.Blocks(build) || build.Sha == records.Commit)
                {
                    outcome = !build.Ready ? "Waiting for checks" : records.Blocks(build) ? "Blocked by rollback history" : "Already current";
                    return 0;
                }
                var source = DeploymentCheckout.Prepare(build);
                var stage = Operations.Create(root, version, _ => { }, source);
                var token = await stage.ReleaseAsync(null, build, null, Operations.Latest);
                tasks.VerifyRunning(plan);
                await stage.ReleaseAsync(null, build, token, Operations.Latest);
                outcome = "Staging deployed";
                // Expire the now-older images without waiting for 03:00. The task keeps its own scope, pin and pause state.
                tasks.RequestRetention();
                return 0;
            }

            // onRemoved receives each removal as it happens, so a later failure cannot hide earlier ones.
            async Task Cleanup(Care action, Action<string>? onRemoved = null)
            {
                var preview = new List<string>();
                var applying = false;
                void Report(string line)
                {
                    preview.Add(line);
                    if (applying && line.StartsWith("Removed", StringComparison.Ordinal)) onRemoved?.Invoke(line);
                }
                // Read Staging Compose from the dedicated master checkout when deployment has created it.
                var checkout = DeploymentCheckout.Location();
                var stage = Operations.Create(root, Dashboard.Version(root), Report, Directory.Exists(checkout) ? checkout : null);
                await stage.Maintain(action, null, null, false, null);
                if (!preview.Any(x => x.StartsWith("Plan ", StringComparison.Ordinal))) return;
                var token = preview.Single(x => x.StartsWith("Review ", StringComparison.Ordinal))[7..];
                tasks.VerifyRunning(plan);
                applying = true;
                await stage.Maintain(action, null, null, false, token);
            }

            Exception? production = null;
            if (plan.Options != "Staging")
            {
                try
                {
                    const string storage = @"D:\RMS";
                    var site = AgentRegistration.ReadRelease(root, storage);
                    await MaintenanceGate.RunAsync(site, _ =>
                    {
                        tasks.VerifyRunning(plan);
                        var cli = DockerPaths.Current().Cli ?? throw new FileNotFoundException();
                        var lifecycle = new Lifecycle(root, storage, new LocalCommands(cli, root), Console.WriteLine);
                        if (plan.Id == Job.Images) lifecycle.RetainImages(site.Version);
                        else outcome = lifecycle.ScheduledBackup(TimeOnly.ParseExact(plan.Options[..5], "HH:mm", CultureInfo.InvariantCulture),
                            plan.Options.EndsWith("-Rotate", StringComparison.Ordinal)
                                ? log => Cleanup(Care.Backups, log).GetAwaiter().GetResult() : null);
                        return Task.CompletedTask;
                    });
                }
                // Each environment is independent: a Production problem must not stop Staging cleanup.
                catch (Exception error) when (plan.Options == "Both") { production = error; }
            }
            if (plan.Options is "Staging" or "Both") await Cleanup(Care.Images);
            if (production != null) throw production;
            if (plan.Id == Job.Images) outcome = "Image retention check completed";
            return 0;
        }
        catch (Exception error)
        {
            outcome = ScheduleResult.Explain(error);
            return error is InvalidDataException ? 2 : 1;
        }
        finally
        {
            if (verified is Job job)
            {
                try { RunHistory.Record(RunHistory.DirectoryPath, job, outcome, DateTimeOffset.Now); }
                catch { /* History is optional and must never change the scheduler result. */ }
            }
        }
    }
}
