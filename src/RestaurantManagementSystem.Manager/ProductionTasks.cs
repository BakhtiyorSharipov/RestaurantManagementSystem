using System.IO;
using System.Security.Principal;
using RestaurantManagementSystem.Manager.Core;

namespace RestaurantManagementSystem.Manager;

internal sealed class ProductionTasks(string root, ProductionRecords records)
{
    private dynamic Read(bool backup)
    {
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true)!)!;
        service.Connect();
        dynamic task = service.GetFolder(@"\").GetTask(backup ? "RMS-Production-Backup" : "RMS-Image-Retention");
        dynamic definition = task.Definition;
        if ((int)definition.Actions.Count != 1) throw new InvalidDataException();
        dynamic action = definition.Actions[1];
        if (!root.Equals((string)action.WorkingDirectory, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException();
        if (backup)
        {
            using var user = WindowsIdentity.GetCurrent();
            string account = definition.Principal.UserId;
            var shell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            if ((int)action.Type != 0 || !shell.Equals((string)action.Path, StringComparison.OrdinalIgnoreCase) ||
                (int)definition.Principal.LogonType != 3 || (int)definition.Principal.RunLevel != 0 ||
                !(user.Name.Equals(account, StringComparison.OrdinalIgnoreCase) || user.User?.Value == account ||
                  new NTAccount(account).Translate(typeof(SecurityIdentifier)).Equals(user.User)))
                throw new InvalidDataException();
            BackupLauncher.Validate(root, (string)action.Arguments);
        }
        return task;
    }

    private static bool Running(dynamic task) => (int)task.State is 2 or 4 || (int)task.GetInstances(0).Count > 0;

    public void Toggle(bool enabled)
    {
        dynamic task = Read(true);
        if (Running(task)) throw new RecoveryProblem("The backup task is running. Wait for it to finish.");
        task.Enabled = enabled;
        if ((bool)Read(true).Enabled != enabled) throw new InvalidDataException();
    }

    public Dashboard Summary(Dashboard panel)
    {
        try { panel = panel with { Retention = Retention() }; }
        catch { panel = panel with { Retention = "Check image retention in Windows Task Scheduler." }; }
        try
        {
            dynamic task = Read(true);
            int result = task.LastTaskResult;
            bool enabled = task.Enabled, running = Running(task);
            DateTime next = task.NextRunTime, last = task.LastRunTime;
            var failed = !running && result is not (0 or 267011);
            var warning = failed ? "Nightly maintenance failed. Check the local log and scheduled task." : "";
            if (failed)
            {
                var file = Path.Combine(records.Logs, $"backup-{last:yyyy-MM-dd}.log");
                if (File.GetLastWriteTime(file) >= last && ProductionRecords.NightlyEvent(file) is { } issue &&
                    issue != "Nightly backup recorded") warning = issue;
            }
            return panel with
            {
                Schedule = running ? "Running" : enabled ? "Enabled" : "Disabled",
                Next = !enabled ? "No scheduled run" : $"Next check {next:g}" + (result == 267011 ? "   |   No runs yet" : ""),
                BackupFailed = failed, BackupWarning = warning
            };
        }
        catch { return panel with { Next = "Check task ownership, launcher and installation folder." }; }
    }

    private string Retention()
    {
        dynamic task = Read(false);
        if (!(bool)task.Enabled) return "Disabled";
        if (Running(task)) return "Running or waiting to retry";
        int result = task.LastTaskResult;
        DateTime last = task.LastRunTime;
        if (result == 267011) return "Enabled, first run pending";
        var file = Path.Combine(records.Logs, "image-retention-status.json");
        var date = File.GetLastWriteTime(file);
        if (date < last.AddSeconds(-2)) return result == 0 ? "No recent Production report." : "Last run failed. Review task history.";
        var report = ProductionRecords.Read(file, 4096);
        var summary = report.GetProperty("status").GetString() switch
        {
            "Verified" => $"Current and previous protected. Removed {report.GetProperty("removed").GetInt32()} references.",
            "MissingPrevious" => "Skipped. Rollback images missing. Keep remaining images until the next verified update.",
            "NoReceipt" => "Skipped. No verified release receipt.",
            "NoPrevious" => "First release. No previous version yet.",
            "Busy" => "Maintenance busy. Check next retry.",
            "Docker" => "Check Docker Desktop and retention logs.",
            "Pending" => "Paused for an incomplete deployment.",
            _ => "Check retention logs and image identities."
        };
        return $"{(result == 0 ? "Checked" : "Failed")} {date:yyyy-MM-dd HH:mm}   {summary}";
    }
}