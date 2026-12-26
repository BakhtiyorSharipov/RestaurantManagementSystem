using System.Globalization;
using System.Text.RegularExpressions;

namespace Rms.Staging;

internal enum Care { Inspect, Backup, Verify, Images, Backups, Recover, Restart }

internal record BackupItem(string Id, long Size, bool Complete)
{
    public string Label => $"{Id}    ·    {Size / 1048576d:N2} MiB    ·    {(Complete ? "Files present" : "Incomplete")}";
}

internal static class MaintenancePolicy
{
    public const string Folder = @"D:\RMS-Backups\Staging";
    internal static bool BackupId(string? id) => DateTime.TryParseExact(id,"yyyy-MM-dd_HH-mm-ss-fff",
        CultureInfo.InvariantCulture,DateTimeStyles.None,out _);

    public static string[] Command(Care action,string? backup,string? approval)
    {
        if (!Enum.IsDefined(action) || (action == Care.Verify ? !BackupId(backup) : backup != null)
            || approval != null && (action == Care.Inspect || !Regex.IsMatch(approval,@"\A[A-F0-9]{64}\z")))
            throw new InvalidDataException("Invalid maintenance request.");
        var list = new List<string> { "staging-maintenance.ps1","-Action",action.ToString() };
        if (backup != null) list.AddRange(["-BackupId",backup]);
        if (approval != null) list.AddRange(["-Approval",approval]);
        return list.ToArray();
    }

    public static BackupItem[] List(string path = Folder)
    {
        static bool Redirected(FileSystemInfo item) => item.Attributes.HasFlag(FileAttributes.ReparsePoint);
        var dir = new DirectoryInfo(path);
        if (!dir.Exists || Redirected(dir) || dir.Parent == null || Redirected(dir.Parent)) return [];
        var items = new List<BackupItem>();
        foreach (var entry in dir.EnumerateDirectories().Where(d => BackupId(d.Name) && !Redirected(d)))
        {
            var files = new[]{"database.dump","uploads.tar.gz","images.txt"}
                .Select(name => new FileInfo(Path.Combine(entry.FullName,name)))
                .Where(file => file.Exists && !Redirected(file) && file.Length > 0).ToList();
            items.Add(new(entry.Name,files.Sum(f=>f.Length),files.Count == 3));
        }
        return items.OrderByDescending(item => item.Id,StringComparer.Ordinal).ToArray();
    }

    public static string Title(Care action) => action switch
    {
        Care.Inspect => "Docker storage",
        Care.Images => "Remove expired Staging tags",
        Care.Backups => "Delete expired Staging backups",
        Care.Recover => "Start stopped Staging services",
        Care.Restart => "Restart Staging apps",
        Care.Backup => "Back up Staging",
        Care.Verify => "Test isolated restore",
        _ => throw new InvalidDataException()
    };
}

internal record DeploymentRun(DateTime Started, string Outcome, string Duration, string Steps, string Detail)
{
    public string Label => $"{Started:g}    ·    {Outcome}    ·    {Duration}";
    internal static DeploymentRun[] Parse(IEnumerable<string> lines,DateTime now,bool active)
    {
        var runs = new List<DeploymentRun>();
        DateTime? start = null;
        var messages = new List<string>();
        var step = 0;
        void Complete(DateTime? end)
        {
            if (start == null) return;
            var running = active && end == null && now-start.Value < TimeSpan.FromHours(3);
            var status = running ? "Running" :
                messages.Any(m => m.StartsWith("Staging deployment verified:")) ? "Deployed" :
                messages.Any(m => m.Contains("rolled back automatically")) ? "Rolled back" :
                messages.Any(m => m.Contains("already runs") || m.StartsWith("No update.") ||
                    m.StartsWith("Waiting for CI") || m.StartsWith("Skipping rolled-back")) ? "No change" :
                messages.Any(m => m.Contains("error") || m.Contains("failed")) ? "Failed" : "Review log";
            var span = (end ?? now) - start.Value;
            var duration = (end == null && !running) || span < TimeSpan.Zero ? "Time unknown" :
                $"{(int)span.TotalMinutes}m {span.Seconds:00}s";
            runs.Add(new(start.Value,status,duration,$"{step}/5",string.Join("\n", messages.TakeLast(120))));
            start = null;
            messages.Clear();
            step = 0;
        }
        foreach (var line in lines)
        {
            var stamp = Regex.Match(line,@"^(Start time|End time|Время начала|Время окончания): (\d{14})$");
            if (stamp.Success && DateTime.TryParseExact(stamp.Groups[2].Value,"yyyyMMddHHmmss",
                CultureInfo.InvariantCulture,DateTimeStyles.None,out var time))
            {
                if (stamp.Groups[1].Value is "Start time" or "Время начала") { Complete(null); start = time; }
                else Complete(time);
            }
            else if (start != null && OperationsPolicy.Progress(line) is string safe)
            {
                if (Regex.IsMatch(safe,@"^\[[1-5]/5\]")) step = safe[1]-'0';
                if (messages.LastOrDefault() != safe) messages.Add(safe);
            }
        }
        Complete(null);
        return runs.AsEnumerable().Reverse().ToArray();
    }

    public static DeploymentRun[] Recent(bool active)
    {
        if (!Directory.Exists(Records.Logs)) return [];
        var files = new DirectoryInfo(Records.Logs).EnumerateFiles("????-??-??.log")
            .Where(f => !f.Attributes.HasFlag(FileAttributes.ReparsePoint))
            .OrderBy(f => f.Name).TakeLast(7);
        IEnumerable<string> Read()
        {
            foreach (var file in files)
            {
                using var stream = new FileStream(file.FullName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
                stream.Position = Math.Max(0,stream.Length-524288);
                using var reader = new StreamReader(stream);
                while(reader.ReadLine() is string line) yield return line;
            }
        }
        return Parse(Read(),DateTime.Now,active).Take(500).ToArray();
    }
}
