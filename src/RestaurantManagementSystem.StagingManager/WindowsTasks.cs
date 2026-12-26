global using System.IO;
using System.Security.Principal;
using System.Security.Cryptography;
using System.Text;

namespace Rms.Staging;

internal record Row(Schedule Job, string State, string Details, string Warning, bool Enabled, string? Identity)
{
    public string Toggle => Enabled ? "Pause" : "Enable";
    public bool Available => Identity != null;
    public bool CanToggle => Available && (Enabled || Warning.Length == 0);
    public bool CanReview => Available && Warning.Length > 0 && !State.Contains("Running");
    public string Color => Enabled ? "#00765D" : "#915116";
}

internal sealed class WindowsTasks(string root)
{
    private sealed class Entry(Job id, dynamic task, string identity, string warning) : ISchedule
    {
        public Job Id => id;
        public string Identity => identity;
        public bool CanEnable => warning.Length == 0;
        public bool Enabled
        {
            get => task.Enabled;
            set
            {
                task.Enabled = value;
            }
        }
    }

    private static dynamic Folder()
    {
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true)!)!;
        service.Connect();
        return service.GetFolder(@"\");
    }

    private (ISchedule Entry, Row Row, object Definition) Read(Schedule job)
    {
        dynamic task = Folder().GetTask(job.Name);
        dynamic def = task.Definition;
        using var user = WindowsIdentity.GetCurrent();
        string account = def.Principal.UserId;
        if ((int)def.Actions.Count != 1 || (int)def.Principal.LogonType != 3 ||
            (int)def.Principal.RunLevel != 0 ||
            !(user.Name.Equals(account,StringComparison.OrdinalIgnoreCase) || user.User?.Value == account ||
              new NTAccount(account).Translate(typeof(SecurityIdentifier)).Equals(user.User)))
            throw new InvalidDataException();
        dynamic action = def.Actions[1];
        var shell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        if ((int)action.Type != 0 || !shell.Equals((string)action.Path,StringComparison.OrdinalIgnoreCase) ||
            !root.Equals((string)action.WorkingDirectory,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException();
        string args = action.Arguments;
        var warning = job.Check(root,args);
        bool enabled = task.Enabled;
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes((string)task.Xml + enabled + warning)));
        DateTime last = task.LastRunTime, next = task.NextRunTime;
        int result = task.LastTaskResult;
        var history = last.Year < 2000 || result == 267011 ? "No runs recorded" :
            $"Last {last:g} · {(result == 0 ? "OK" : $"code {result}")}";
        var state = enabled ? "Enabled" : "Paused";
        if ((int)task.State == 4 || (int)task.GetInstances(0).Count > 0) state += " · Running";
        if (enabled && next.Year >= 2000) history += $"    Next {next:g}";
        return (new Entry(job.Id, task, key, warning), new Row(job,state,history,warning,enabled,key), def);
    }

    internal record Approval(Row Original, string Arguments, string[] Changes);

    private (Approval Plan, object Definition) Review(Row row)
    {
        OperationsPolicy.CheckRoot(root);
        var current = Read(row.Job);
        if (!current.Row.CanReview || current.Row.Identity != row.Identity)
            throw new InvalidDataException("Task changed or busy. Refresh first.");
        dynamic def = current.Definition;
        string args = def.Actions[1].Arguments;
        var plan = OperationsPolicy.RefreshPlan(row.Job,root,args);
        if (plan.Files.Length == 0) throw new InvalidDataException("No changes to approve.");
        return (new Approval(row,plan.Arguments,plan.Files), current.Definition);
    }

    public Approval Preview(Row row) => Review(row).Plan;

    public void Approve(Approval approved)
    {
        var (plan, definition) = Review(approved.Original);
        if (approved.Arguments != plan.Arguments) throw new InvalidDataException("Files changed during review.");
        var row = plan.Original;
        dynamic def = definition;
        def.Actions[1].Arguments = plan.Arguments;
        // TASK_UPDATE | TASK_IGNORE_REGISTRATION_TRIGGERS, TASK_LOGON_INTERACTIVE_TOKEN.
        // Keep the registered definition, principal, triggers, options and enabled flag.
        Folder().RegisterTaskDefinition(row.Job.Name,def,4 | 32,def.Principal.UserId,null,3,null);
        var check = Read(row.Job);
        dynamic saved = check.Definition;
        if ((string)saved.Actions[1].Arguments != approved.Arguments ||
            check.Row.Enabled != row.Enabled || check.Row.Warning != "")
            throw new InvalidDataException("Task verification failed. Inspect the task in Windows.");
    }

    public DateTime? StagingStart()
    {
        try { return (DateTime)Folder().GetTask(Schedule.All.Single(j => j.Id == Job.Staging).Name).LastRunTime; }
        catch { return null; }
    }

    public Row[] Snapshot() => Schedule.All.Select(job =>
    {
        try { return Read(job).Row; }
        catch (Exception ex)
        {
            var message = ex.HResult == unchecked((int)0x80070002) ? "Task not installed" :
                $"Check account, repository and task definition ({ex.GetType().Name})";
            return new Row(job,"Unavailable",message,"",false,null);
        }
    }).ToArray();

    public void Change(Row[] rows, bool enable) =>
        ScheduleChanges.Apply(rows.ToDictionary(r => r.Job.Id,r => r.Identity!),enable,
            id => Read(Schedule.All.Single(j => j.Id == id)).Entry);
}
