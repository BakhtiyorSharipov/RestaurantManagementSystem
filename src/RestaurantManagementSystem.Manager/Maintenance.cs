using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using RestaurantManagementSystem.Manager.Core;

namespace RestaurantManagementSystem.Manager;

internal enum Operation { Status, Logs, Backup, Enable, Disable, Recover, Restart, Rollback }
public sealed record BackupRow(string Date, string Kind, string Size);

public sealed record Dashboard
{
    public string Docker { get; init; } = "—";
    public string Api { get; init; } = "—";
    public string Db { get; init; } = "—";
    public string Client { get; init; } = "—";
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

internal static class Maintenance
{
    public static async Task<Dashboard> RunAsync(string root, Operation action, Version version, string previous)
    {
        var script = Path.Combine(AppContext.BaseDirectory, "maintenance.ps1");
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,
            @"WindowsPowerShell\v1.0\powershell.exe"))
        {
            WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8,
            ArgumentList = { "-NoProfile", "-NonInteractive", "-STA", "-ExecutionPolicy", "Bypass",
                "-File", script, "-Action", action.ToString(), "-Version", version.ToString() }
        };
        if (action == Operation.Rollback)
        {
            if (ReleasePolicy.ParseVersion(previous) is not { } target || target >= version)
                throw new InvalidOperationException();
            start.ArgumentList.Add("-Previous");
            start.ArgumentList.Add(previous);
        }
        start.Environment.Remove("PSModulePath");
        using var process = Process.Start(start) ?? throw new IOException();
        var errors = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
        var output = process.StandardOutput.ReadToEndAsync();
        if (action is Operation.Status or Operation.Logs or Operation.Recover)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(action == Operation.Recover ? 240 : 45));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException)
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
                throw;
            }
        }
        else await process.WaitForExitAsync(); // Never interrupt backup or deployment.
        await errors;
        var lines = (await output).Split('\n');
        if (action == Operation.Recover && process.ExitCode != 0)
            throw new RecoveryProblem(lines.LastOrDefault(line => line.StartsWith("RMS-FAILED ", StringComparison.Ordinal))?.Trim() switch
            {
                "RMS-FAILED Busy" => "Maintenance is active or a release is pending. Check Production records before retrying.",
                "RMS-FAILED Version" => "The configured version changed. Refresh Overview before retrying.",
                "RMS-FAILED Container" => "A restaurant container is missing. Check Docker Desktop. Do not reset Docker or reinstall.",
                "RMS-FAILED Volume" => "The database or uploads volume does not match this installation. Preserve all volumes.",
                "RMS-FAILED Identity" => "A service belongs to another folder, project or version. Verify the installation before recovery.",
                "RMS-FAILED Exited" => "A service stopped after launch. Check the container logs.",
                "RMS-FAILED Start" => "Docker could not start a service. Check port 8080 and the container logs.",
                "RMS-FAILED Health" => "The services did not pass health checks. Refresh Overview and inspect the unhealthy service.",
                _ => "Could not recover services. Check Docker Desktop, the Manager helper and Production records."
            });
        var payload = lines.SingleOrDefault(line => line.StartsWith("RMS-DATA ", StringComparison.Ordinal));
        if (process.ExitCode != 0 || payload is null) throw new IOException();
        var data = JsonSerializer.Deserialize<Dashboard>(payload[9..],
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? throw new InvalidDataException();
        if (action is not (Operation.Status or Operation.Logs) && data.Result != action.ToString() &&
            !(action == Operation.Rollback && data.Result == "Cancelled")) throw new InvalidDataException();
        return data;
    }
}
