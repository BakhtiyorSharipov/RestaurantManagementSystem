using RestaurantManagementSystem.Operations.Core;
using System.IO;
using System.Security.Principal;
using RestaurantManagementSystem.Manager.Core;

namespace RestaurantManagementSystem.Manager;

internal sealed class ProductionTasks(string root, ProductionRecords records)
{
    private static dynamic Connect()
    {
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true)!)!;
        service.Connect();
        return service;
    }

    private static void Validate(dynamic task, string root, RestaurantSchedule job, string? pin)
    {
        dynamic definition = task.Definition;
        if ((int)definition.Actions.Count != 1) throw new InvalidDataException();
        dynamic action = definition.Actions[1];
        using var user = WindowsIdentity.GetCurrent();
        string account = definition.Principal.UserId;
        if ((int)action.Type != 0 || !root.Equals((string)action.WorkingDirectory, StringComparison.OrdinalIgnoreCase) ||
            (int)definition.Principal.LogonType != 3 || (int)definition.Principal.RunLevel != 0 ||
            !(user.Name.Equals(account, StringComparison.OrdinalIgnoreCase) || user.User?.Value == account ||
              new NTAccount(account).Translate(typeof(SecurityIdentifier)).Equals(user.User)))
            throw new InvalidDataException();
        string executable = action.Path, arguments = action.Arguments;
        if (executable.Equals(Path.Combine(root, "Manager", AgentRegistration.FileName), StringComparison.OrdinalIgnoreCase))
        {
            if (root is not (@"C:\RMS" or @"D:\RMS") ||
                arguments != job.Arguments(pin ?? RestaurantSchedule.InstalledPin(root))) throw new InvalidDataException();
            return;
        }
        var shell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        if (!shell.Equals(executable, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException();
        // Developer image jobs may include Staging. Keep their historical status read-only here.
        if (!job.Backup && root is not (@"C:\RMS" or @"D:\RMS")) return;
        BackupLauncher.Validate(root, arguments, !job.Backup);
    }

    private dynamic Read(bool backup)
    {
        var job = new RestaurantSchedule(backup ? ScheduledJob.Backup : ScheduledJob.Images);
        dynamic task = Connect().GetFolder(@"\").GetTask(job.Name);
        Validate(task, root, job, null);
        return task;
    }

    // Check both slots before creating either. Never update an existing trigger or its enabled state.
    internal static void Configure(string directory, string pin, bool nightly, bool images, bool resume)
    {
        if (directory is not (@"C:\RMS" or @"D:\RMS") || RestaurantSchedule.InstalledPin(directory) != pin)
            throw new SetupProblem("The installed kit differs from the signed package. Check the restaurant folder.");
        dynamic service = Connect();
        dynamic folder = service.GetFolder(@"\");
        var missing = new List<RestaurantSchedule>();
        foreach (var kind in Enum.GetValues<ScheduledJob>())
        {
            var job = new RestaurantSchedule(kind);
            dynamic task;
            try { task = folder.GetTask(job.Name); }
            catch (Exception e) when (e.HResult == unchecked((int)0x80070002))
            {
                if (job.Backup ? nightly : images) missing.Add(job);
                continue;
            }
            Validate(task, directory, job, pin);
            if (!resume || Running(task)) throw new SetupProblem($"Check {job.Name} in Task Scheduler before retrying.");
        }
        using var user = WindowsIdentity.GetCurrent();
        foreach (var job in missing)
        {
            dynamic definition = service.NewTask(0);
            ScheduleDefinition.Fill(definition, job, directory, pin, user.Name, DateTime.Today);
            folder.RegisterTaskDefinition(job.Name, definition, 2, user.Name, null, 3, null); // TASK_CREATE only
            dynamic saved = folder.GetTask(job.Name);
            Validate(saved, directory, job, pin);
            if (!(bool)saved.Enabled) throw new SetupProblem($"Check {job.Name} in Task Scheduler.");
        }
    }

    internal static bool SupportsNightlyCopies(string directory)
    {
        var job = new RestaurantSchedule(ScheduledJob.Backup);
        dynamic task = Connect().GetFolder(@"\").GetTask(job.Name);
        Validate(task,directory,job,null);
        if ((string)task.Definition.Actions[1].Path == Path.Combine(directory,"Manager",AgentRegistration.FileName))
            return true;
        var legacy = Path.Combine(directory,"scripts","nightly-backup.ps1");
        ProductionRecords.Regular(legacy);
        return File.ReadAllText(legacy).Contains("Invoke-ExternalBackup -Mode Nightly");
    }

    internal static void AssertEmpty()
    {
        foreach (dynamic task in Connect().GetFolder(@"\").GetTasks(1))
            if (((string)task.Name).StartsWith("RMS-",StringComparison.OrdinalIgnoreCase))
                throw new SetupProblem("An RMS task already exists. Review Task Scheduler.");
    }

    internal static void RemoveOwned(string directory, string pin)
    {
        Configure(directory,pin,false,false,true);
        dynamic folder = Connect().GetFolder(@"\");
        foreach (var kind in Enum.GetValues<ScheduledJob>())
        {
            var job = new RestaurantSchedule(kind);
            dynamic task;
            try { task = folder.GetTask(job.Name); }
            catch (Exception e) when (e.HResult == unchecked((int)0x80070002)) { continue; }
            Validate(task,directory,job,pin);
            if (Running(task)) throw new SetupProblem("A scheduled job is active.");
            folder.DeleteTask(job.Name,0);
        }
    }

    private static bool Running(dynamic task) => (int)task.State is 2 or 4 || (int)task.GetInstances(0).Count > 0;

    public void Toggle(bool backup, bool enabled)
    {
        if (!backup && root is not (@"C:\RMS" or @"D:\RMS"))
            throw new RecoveryProblem("Manage the shared developer image schedule in Staging Manager.");
        dynamic task = Read(backup);
        if (enabled && string.Equals((string)task.Definition.Actions[1].Path,
            Path.Combine(root, "Manager", AgentRegistration.FileName), StringComparison.OrdinalIgnoreCase))
            ManagerFiles.VerifyInstallation(Path.Combine(root, "Manager", AgentRegistration.FileName));
        if (Running(task)) throw new RecoveryProblem("The scheduled task is running. Wait for it to finish.");
        task.Enabled = enabled;
        if ((bool)Read(backup).Enabled != enabled) throw new InvalidDataException();
    }

    public Dashboard Summary(Dashboard panel)
    {
        try
        {
            dynamic task = Read(false);
            bool editable = (root is @"C:\RMS" or @"D:\RMS") && !Running(task);
            panel = panel with { Retention = Retention(task), RetentionEnabled = editable ? (bool)task.Enabled : null };
        }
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

    private string Retention(dynamic task)
    {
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