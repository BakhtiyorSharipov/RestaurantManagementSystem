using System.IO;
using System.Text.RegularExpressions;
using RestaurantManagementSystem.Operations.Core;
using RestaurantManagementSystem.Manager.Core;

namespace RestaurantManagementSystem.Manager;

internal enum Operation { Status, Logs, Backup, Enable, Disable, EnableImages, DisableImages, Recover, Restart, Rollback, Resolve, ResetOwner }

public sealed record Dashboard
{
    public string Docker { get; init; } = "—";
    public string Api { get; init; } = "—";
    public string Db { get; init; } = "—";
    public string Client { get; init; } = "—";
    public bool? RetentionEnabled { get; init; }
    public string Retention { get; init; } = "Refresh to check image retention";
    public string Schedule { get; init; } = "Unavailable";
    public string Next { get; init; } = "Refresh to check the Windows task";
    public string Previous { get; init; } = "";
    public bool Pending { get; init; }
    public BackupRow[] Backups { get; init; } = [];
    public bool HistoryError { get; init; }
    public bool BackupFailed { get; init; }
    public string LastNightly { get; init; } = "";
    public string BackupWarning { get; init; } = "";
    public string[] Events { get; init; } = [];
    public string? Result { get; init; }
    public string History => HistoryError ? "Backup folder unavailable" : $"{Backups.Length} backup folders";
    public string RollbackLabel => Previous.Length == 0 ? "No verified rollback pair available" : $"Previous version  {Previous}";
}

internal sealed class RecoveryProblem(string message) : Exception(message);

internal sealed class Maintenance
{
    private readonly string root;
    private readonly Version version;
    private readonly Restaurant site;
    private readonly ProductionRecords records;
    private readonly ProductionTasks tasks;
    private readonly IServiceControl? docker;

    private Maintenance(string root, Version version)
    {
        this.root = root;
        this.version = version;
        site = new Restaurant(Deployment.Production, version.ToString());
        records = new(root.Equals(@"C:\RMS", StringComparison.OrdinalIgnoreCase) ? @"C:\RMS" : @"D:\RMS");
        tasks = new(root, records);
        if (DockerPaths.Current().Cli is { } cli) docker = new DesktopProbes(cli);
    }

    private void CheckRelease()
    {
        ProductionRecords.Regular(root);
        var env = Path.Combine(root, ".env");
        ProductionRecords.Regular(env);
        var lines = File.ReadLines(env).Where(s => Regex.IsMatch(s, @"^\s*(export\s+)?RMS_VERSION\s*=", RegexOptions.IgnoreCase));
        if (!lines.SequenceEqual([$"RMS_VERSION={version}"])) throw new OperationFailure(Failure.Version);
    }

    private void CheckWrite()
    {
        CheckRelease();
        if (records.Pending) throw new OperationFailure(Failure.Pending);
    }

    public static Task<Dashboard> RunAsync(string root, Operation action, Version version, string previous, string? secret = null) =>
        Task.Run(() => new Maintenance(root, version).ExecuteAsync(action, previous, secret));

    private async Task<Dashboard> ExecuteAsync(Operation action, string previous, string? secret)
    {
        try
        {
            CheckRelease();
            if (action == Operation.Status) return await StatusAsync();
            if (action == Operation.Logs) return await LogsAsync();
            if (action == Operation.Rollback)
            {
                CheckWrite();
                if (previous.Length == 0 || previous != await PreviousAsync(default)) throw new InvalidDataException();
                await new KitMaintenance(root, records).RollbackAsync(version, previous);
                return new() { Result = "Rollback" };
            }
            if (action == Operation.Resolve)
            {
                var outcome = "";
                await MaintenanceGate.RunAsync(site, _ =>
                {
                    if (!records.Pending) throw new InvalidDataException();
                    outcome = new KitMaintenance(root, records).ResolvePending();
                    return Task.CompletedTask;
                });
                return new() { Result = "Resolve" + outcome };
            }
            await MaintenanceGate.RunAsync(site, async _ =>
            {
                CheckWrite();
                if (action is Operation.Enable or Operation.Disable or Operation.EnableImages or Operation.DisableImages)
                {
                    tasks.Toggle(action is Operation.Enable or Operation.Disable, action is Operation.Enable or Operation.EnableImages);
                    return;
                }
                var control = new ServiceControl(site, root, docker ?? throw new OperationFailure(Failure.Cli));
                if (action == Operation.Backup)
                {
                    await control.ReadAsync(Service.Database, default);
                    await control.ReadAsync(Service.Api, default);
                    CheckWrite();
                    new KitMaintenance(root, records).Backup(version);
                }
                else if (action == Operation.ResetOwner)
                {
                    await control.ReadAsync(Service.Database, default);
                    CheckWrite();
                    new KitMaintenance(root, records).ResetOwner(version, secret ?? "");
                }
                else if (action is Operation.Restart or Operation.Recover)
                {
                    using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(4));
                    await control.RestoreAsync(action == Operation.Restart, CheckWrite, limit.Token);
                }
                else throw new InvalidOperationException();
            });
            return new() { Result = action.ToString() };
        }
        catch (NotSupportedException)
        {
            throw new RecoveryProblem("This restaurant version cannot reset the owner password yet. It becomes available after the next restaurant update.");
        }
        catch (OperationFailure ex)
        {
            throw new RecoveryProblem(ex.Reason switch
            {
                Failure.Pending => "An update did not finish. Use Resolve interrupted update on Overview.",
                Failure.Busy or Failure.Interrupted => "Maintenance is active or was interrupted. Wait a minute and refresh.",
                Failure.Version => "The configured release changed or is ambiguous. Check RMS_VERSION and refresh.",
                Failure.Volume => "Unexpected database or uploads volume. Preserve all volumes and verify the installation.",
                Failure.Identity => "Check container ownership, installation folder and release version.",
                Failure.Cli or Failure.Engine or Failure.Platform => "Check Docker Desktop and its local Linux engine.",
                Failure.Container => "A container could not be inspected. Check Docker Desktop without resetting it.",
                Failure.Start or Failure.Exited => "Service start failed. Check port 8080 and container logs.",
                _ => "Service verification failed. Check Docker health and refresh Overview."
            });
        }
    }

    private async Task<string> PreviousAsync(CancellationToken token)
    {
        var pair = records.Rollback(version);
        if (docker == null || await docker.ImageAsync(Service.Api, pair.Previous, token) != pair.Api ||
            await docker.ImageAsync(Service.Frontend, pair.Previous, token) != pair.Client) return "";
        return pair.Previous.ToString();
    }

    // Startup polling must not repeatedly enumerate backup folders, contact Task Scheduler
    // or inspect rollback images while the engine is still initializing.
    internal static Task<Dashboard> ProbeAsync(string root, Version version) => Task.Run(async () =>
    {
        var reader = new Maintenance(root, version);
        reader.CheckRelease();
        if (reader.records.Pending) return new Dashboard { Pending = true };
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        return await reader.HealthAsync(timeout.Token);
    });

    private async Task<Dashboard> HealthAsync(CancellationToken token)
    {
        var snapshot = docker == null ? new Snapshot(Failure.Cli, []) : await new DockerHealth(docker).CheckAsync(site, token: token);
        string State(Service service) => snapshot.Services.SingleOrDefault(s => s.Service == service)?.Container?.Health.ToString()
            ?? (snapshot.EngineError == null ? "Check setup" : "Unknown");
        return new Dashboard
        {
            Pending = records.Pending, Docker = snapshot.EngineError == null ? "Running" : "Offline",
            Api = State(Service.Api), Client = State(Service.Frontend), Db = State(Service.Database)
        };
    }

    private async Task<Dashboard> StatusAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var token = timeout.Token;
        var panel = await HealthAsync(token);
        if (!panel.Pending && panel.Docker == "Running")
        {
            try { panel = panel with { Previous = await PreviousAsync(token) }; }
            catch (Exception e) when (e is not OutOfMemoryException) { /* No verified rollback pair. */ }
        }
        try
        {
            var rows = records.History();
            var nightly = rows.FirstOrDefault(row => row.Kind == "Nightly");
            panel = panel with { Backups = rows, LastNightly = nightly == null ? "No nightly backup recorded" : $"Last nightly backup   {nightly.Date}" };
        }
        catch { panel = panel with { HistoryError = true, LastNightly = "Backup history unavailable" }; }
        return tasks.Summary(panel);
    }

    private async Task<Dashboard> LogsAsync()
    {
        var events = new List<string>();
        try { events.AddRange(records.Events()); }
        catch { events.Add("Deployment records unavailable"); }
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        foreach (var service in Enum.GetValues<Service>())
        {
            try
            {
                if (docker == null) throw new IOException();
                var item = site.Inspect(service, await docker.InspectAsync(site, service, timeout.Token));
                var log = await docker.LogsAsync(item.Id, timeout.Token);
                var alerts = log.Split('\n').Select(ProductionRecords.Alert).OfType<string>().Order().TakeLast(20).ToArray();
                if (alerts.Length == 0) events.Add($"{service} - no matching errors in the last 200 lines");
                else events.AddRange(alerts.Select(alert => $"{service}   {alert}"));
            }
            catch { events.Add($"{service} - logs unavailable"); }
        }
        return new() { Events = events.ToArray() };
    }
}
