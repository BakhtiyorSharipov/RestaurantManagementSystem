using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Rms.Staging;

internal enum Job { Staging, Backup, Images }

internal record Schedule(Job Id, string Title, string Name)
{
    public static readonly Schedule[] All =
    [
        new(Job.Staging, "Staging deployment", "RMS-Staging-Update"),
        new(Job.Backup, "Production backup", "RMS-Production-Backup"),
        new(Job.Images, "Docker image retention", "RMS-Image-Retention")
    ];
}

internal interface ISchedule
{
    Job Id { get; }
    bool Enabled { get; set; }
    string Identity { get; }
    bool CanEnable { get; }
}

internal static class ScheduleChanges
{
    // Resolve every task before the first write. On failure restore only flags changed here.
    public static void Apply(IReadOnlyDictionary<Job,string> expected, bool enable, Func<Job, ISchedule> resolve)
    {
        if (expected.Count is not (1 or 3)) throw new InvalidOperationException();
        var changes = new Stack<(ISchedule Task, bool Before)>();
        var plan = expected.Select(pair =>
        {
            var task = resolve(pair.Key);
            if ((enable && !task.Enabled && !task.CanEnable) || !Enum.IsDefined(pair.Key) || task.Id != pair.Key || task.Identity != pair.Value)
                throw new InvalidOperationException("Task changed during confirmation.");
            return (Task: task, Before: task.Enabled);
        }).ToArray();
        try
        {
            foreach (var step in plan)
            {
                if (step.Before == enable) continue;
                changes.Push(step);
                step.Task.Enabled = enable;
                if (resolve(step.Task.Id).Enabled != enable) throw new InvalidOperationException();
            }
        }
        catch
        {
            foreach (var step in changes)
            {
                try { step.Task.Enabled = step.Before; }
                catch { /* The dashboard always re-reads all three flags after a failure. */ }
            }
            throw;
        }
    }
}


internal record NativeJob(Job Id, string Options, string Pin)
{
    internal string Arguments => $"--scheduled {Id} {Options} {Pin}";

    internal static NativeJob Parse(string[] args)
    {
        if (args is not ["--scheduled", var name, var mode, var hash] ||
            !Regex.IsMatch(hash, name == "Backup" ? @"\A[A-F0-9]{128}\z" : @"\A[A-F0-9]{64}\z")) throw new InvalidDataException();
        var job = name switch
        {
            "Staging" when mode == "Deploy" => Job.Staging,
            "Backup" when Regex.IsMatch(mode, @"\A(?:[01][0-9]|2[0-3]):[0-5][0-9]-(Rotate|Keep)\z") => Job.Backup,
            "Images" when mode is "Both" or "Staging" or "Production" => Job.Images,
            _ => throw new InvalidDataException()
        };
        return new(job, mode, hash);
    }

    internal static string Digest(string root, string exe, Job id, string options, string? runnerBytes = null)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes($"{root}\0{exe}\0{id}\0{options}\0"));
        void Add(string path)
        {
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException();
            using var stream = File.OpenRead(path);
            hash.AppendData(SHA256.HashData(stream));
        }
        Add(runnerBytes ?? exe);
        var production = "";
        if (id == Job.Backup)
        {
            // Preserve the local-only Compose approval separately across runner upgrades.
            var path = Path.Combine(root, "docker-compose.yml");
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException();
            using var stream = File.OpenRead(path);
            production = Convert.ToHexString(SHA256.HashData(stream));
            hash.AppendData(Convert.FromHexString(production));
        }
        if (id == Job.Staging)
        {
            // Scheduled releases read only the dedicated checkout, verified against the embedded file.
            hash.AppendData("isolated-master-v1"u8);
        }
        else if (options.EndsWith("-Rotate", StringComparison.Ordinal) ||
            (id == Job.Images && options != "Production")) Add(Path.Combine(root, "docker-compose.staging.yml"));
        return production + Convert.ToHexString(hash.GetHashAndReset());
    }
}
