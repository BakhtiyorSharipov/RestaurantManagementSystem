global using System.IO;
using System.Security.Principal;
using System.Security.Cryptography;
using System.Text;

namespace Rms.Staging;

internal record Row(Schedule Job, string State, string Details, string Warning, bool Enabled, string? Identity, bool Native = false, bool Missing = false, TriggerRepair Trigger = TriggerRepair.None)
{
    public string Toggle => Enabled ? "Pause" : "Enable";
    public bool Available => Identity != null;
    public bool CanToggle => Available && (Enabled || Warning.Length == 0);
    public string NativeLabel => Missing ? "Create…" : Native ? "Repair…" : "Use native…";
    public bool CanMigrate => Missing || Available && !Enabled && !State.Contains("Running") && (Native ? Warning.Length > 0 : Warning.Length == 0);
    public bool CanReview => !Native && Available && Warning.Length > 0 && !State.Contains("Running");
    public string Color => Enabled ? "#00765D" : "#915116";
}

internal sealed partial class WindowsTasks(string root, string? registeredRunner = null)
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

    private static dynamic ServiceConnection()
    {
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true)!)!;
        service.Connect();
        return service;
    }

    private static dynamic Folder() => ServiceConnection().GetFolder(@"\");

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
        var native = !shell.Equals((string)action.Path,StringComparison.OrdinalIgnoreCase);
        if ((int)action.Type != 0 ||
            !root.Equals((string)action.WorkingDirectory,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException();
        string args = action.Arguments;
        string warning;
        if (native)
        {
            string path = action.Path;
            var plan = NativeJob.Parse(args.Split(' '));
            if (plan.Id != job.Id || !string.Equals(path, registeredRunner ?? Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException();
            warning = plan.Pin == NativeJob.Digest(root, path, plan.Id, plan.Options) ? "" : "Native runner or Compose changed. Pause and review.";
        }
        else warning = job.Check(root,args);
        var trigger = native ? NativeDefinition.Inspect((object)def) : TriggerRepair.None;
        if (trigger != TriggerRepair.None)
            warning = ((trigger == TriggerRepair.Create ? "Missing" : "Disabled") + " trigger. Pause and repair. " + warning).TrimEnd();
        bool enabled = task.Enabled;
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes((string)task.Xml + enabled + warning)));
        DateTime last = task.LastRunTime, next = task.NextRunTime;
        int result = task.LastTaskResult;
        var history = last.Year < 2000 || result == 267011 ? "No runs recorded" :
            $"Last {last:g} · {ScheduleResult.Describe(result)}";
        if (result is 1 or 2 && native)
        {
            try
            {
                var detail = RunHistory.Read(RunHistory.DirectoryPath, job.Id).Split(Environment.NewLine)[0];
                if (detail.StartsWith($"{last:g}   ", StringComparison.Ordinal)) history += "    " + detail;
            }
            catch { /* The scheduler result remains available if history is damaged. */ }
        }
        var state = enabled ? "Enabled" : "Paused";
        if ((int)task.State is 2 or 4 || (int)task.GetInstances(0).Count > 0) state += " · Running";
        if (enabled && next.Year >= 2000) history += $"    Next {next:g}";
        return (new Entry(job.Id, task, key, warning), new Row(job,state,(native ? "Native · " : "Legacy · ") + history,warning,enabled,key,native,false,trigger), def);
    }

    internal void VerifyRunning(NativeJob plan)
    {
        var current = Read(Schedule.All.Single(j => j.Id == plan.Id));
        dynamic def = current.Definition;
        if (!current.Row.Native || !current.Row.Enabled || current.Row.Warning != "" ||
            (string)def.Actions[1].Arguments != plan.Arguments || !current.Row.State.Contains("Running"))
            throw new InvalidDataException();
    }

    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("SingleFile", "IL3000",
        Justification = "Empty assembly location is required to pin the entire single-file runner.")]
    private static string PublishedRunner()
    {
        var exe = Environment.ProcessPath!;
        if (Path.GetFileName(exe) != "RMS-Staging-Manager.exe" || typeof(WindowsTasks).Assembly.Location.Length != 0)
            throw new InvalidDataException("Use a published single-file Staging Manager.");
        return exe;
    }

    internal NativeJob PreviewNative(Row row, string? options = null)
    {
        OperationsPolicy.CheckRoot(root);
        var exe = PublishedRunner();
        var current = Snapshot().Single(r => r.Job == row.Job);
        if (!current.CanMigrate || current.Identity != row.Identity || current.Missing != row.Missing)
            throw new InvalidDataException("Pause the task and refresh first.");
        string mode;
        NativeJob? original = null;
        if (current.Missing)
        {
            mode = options ?? NativeDefinition.Defaults(row.Job.Id);
        }
        else
        {
            var observed = Read(row.Job);
            if (observed.Row.Identity != row.Identity) throw new InvalidDataException("Task changed during review.");
            dynamic def = observed.Definition;
            string args = def.Actions[1].Arguments;
            if (current.Native)
            {
                original = NativeJob.Parse(args.Split(' '));
                mode = original.Options;
            }
            else if (row.Job.Check(root, args, out mode) != "")
                throw new InvalidDataException("Check the original task pins.");
        }
        var digest = NativeJob.Digest(root, exe, row.Job.Id, mode);
        if (row.Job.Id == Job.Backup && original != null && original.Pin[..64] != digest[..64])
            throw new InvalidDataException("Review local Production compose changes separately.");
        if (row.Job.Id == Job.Staging || mode.EndsWith("-Rotate", StringComparison.Ordinal) ||
            (row.Job.Id == Job.Images && mode != "Production"))
            OperationsPolicy.VerifiedHash(root, "docker-compose.staging.yml");
        return NativeJob.Parse(["--scheduled", row.Job.Id.ToString(), mode, digest]);
    }

    internal void Migrate(Row row, NativeJob approved)
    {
        if (PreviewNative(row, approved.Options) != approved) throw new InvalidDataException("Files changed during review.");
        if (row.Missing)
        {
            using var user = WindowsIdentity.GetCurrent();
            dynamic service = ServiceConnection();
            dynamic definition = service.NewTask(0);
            NativeDefinition.Fill((object)definition, user.Name, root, PublishedRunner(), approved, DateTime.Now);
            // Create only, disabled, ignore registration triggers. An intervening registration must fail.
            service.GetFolder(@"\").RegisterTaskDefinition(row.Job.Name, definition, 2 | 8 | 32, user.Name, null, 3, null);
        }
        else
        {
            var current = Read(row.Job);
            if (current.Row.Identity != row.Identity || !current.Row.CanMigrate) throw new InvalidDataException();
            dynamic def = current.Definition;
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RMS", "TaskHistory");
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, $"{row.Job.Name}-{Guid.NewGuid():N}.xml");
            File.WriteAllText(path, (string)def.XmlText, Encoding.Unicode);
            if (row.Native) NativeDefinition.Repair((object)def, approved, row.Trigger, DateTime.Now);
            def.Actions[1].Path = Environment.ProcessPath!;
            def.Actions[1].Arguments = approved.Arguments;
            def.Settings.Enabled = false;
            // TASK_UPDATE | TASK_DISABLE | TASK_IGNORE_REGISTRATION_TRIGGERS
            Folder().RegisterTaskDefinition(row.Job.Name, def, 4 | 8 | 32, def.Principal.UserId, null, 3, null);
        }
        var saved = Read(row.Job);
        dynamic check = saved.Definition;
        if (saved.Row.Enabled || !saved.Row.Native || saved.Row.Warning != "" ||
            (string)check.Actions[1].Arguments != approved.Arguments)
            throw new InvalidDataException("Review the saved task in Task Scheduler.");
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
            if (ex.HResult == unchecked((int)0x80070002))
                return new Row(job,"Missing","Create a paused task for this Windows account.","",false,null,Missing:true);
            var message =
                $"Check account, repository and task definition ({ex.GetType().Name})";
            return new Row(job,"Unavailable",message,"",false,null);
        }
    }).ToArray();

    public void Change(Row[] rows, bool enable) =>
        ScheduleChanges.Apply(rows.ToDictionary(r => r.Job.Id,r => r.Identity!),enable,
            id => Read(Schedule.All.Single(j => j.Id == id)).Entry);
}
