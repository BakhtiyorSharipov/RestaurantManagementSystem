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

    internal const string Prefix = "-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -EncodedCommand ";

    // Compare the whole launcher with the reviewed installer template. Never evaluate task text.
    internal string Template()
    {
        using var input = typeof(Schedule).Assembly.GetManifestResourceStream(Id + ".template")!;
        using var reader = new StreamReader(input);
        var source = reader.ReadToEnd().ReplaceLineEndings("\n");
        return source.Split("$launcher = @'\n")[1].Split("\n'@")[0];
    }

    internal string Check(string root, string arguments)
    {
        if (!arguments.StartsWith(Prefix, StringComparison.Ordinal)) throw new InvalidDataException();
        var code = Encoding.Unicode.GetString(Convert.FromBase64String(arguments[Prefix.Length..])).ReplaceLineEndings("\n");
        var token = Id == Job.Backup ? "__CONFIG__" : "__SETTINGS__";
        var match = Regex.Match(code, @"(?m)^\$(?:task|settings|config) = '(.+)' \| ConvertFrom-Json$");
        if (!match.Success) throw new InvalidDataException();
        var raw = match.Groups[1].Value;
        if (raw.Replace("''", "").Contains((char)39) || raw.Contains((char)0x2019) ||
            raw.Contains((char)0x2018) || raw.Contains((char)0x201A) || raw.Contains((char)0x201B))
            throw new InvalidDataException();
        using var json = JsonDocument.Parse(raw.Replace("''", "'"));
        var config = json.RootElement;
        if (!root.Equals(config.GetProperty("root").GetString(), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException();
        var template = Template();
        if (Id == Job.Backup)
        {
            var time = Regex.Match(code, @"-ScheduledAt '([01]\d:[0-5]\d|2[0-3]:[0-5]\d)'$");
            if (!time.Success) throw new InvalidDataException();
            _ = config.GetProperty("retention").GetBoolean();
            template = template.Replace("__AT__", time.Groups[1].Value);
        }
        if (Id == Job.Images)
        {
            var scope = config.GetProperty("environment").GetString();
            if (scope is not ("Both" or "Production" or "Staging")) throw new InvalidDataException();
            template = template.Replace("__SCOPE__", scope);
        }
        if (code != template.Replace(token, raw)) throw new InvalidDataException();
        var hashes = config.GetProperty("hashes");
        string[] scripts = Id switch
        {
            Job.Staging => ["update-staging","environment","deploy","backup","image-policy"],
            Job.Backup => ["nightly-backup","backup-policy","backup","environment","staging-retention","install-nightly-backup"],
            _ => ["environment","image-policy","image-retention","install-image-retention"]
        };
        var names = hashes.EnumerateObject().Select(item => item.Name).ToList();
        var allowed = scripts.Select(script => @"scripts\" + script + ".ps1").ToHashSet();
        if (Id != Job.Images) allowed.Add(Id == Job.Backup ? "docker-compose.yml" : "docker-compose.staging.yml");
        if (Id == Job.Backup && names.Contains(@"scripts\install-staging-task.ps1"))
            allowed.Add(@"scripts\install-staging-task.ps1");
        if (names.Count != allowed.Count || !allowed.SetEquals(names)) throw new InvalidDataException();
        foreach (var item in hashes.EnumerateObject())
        {
            if (!Regex.IsMatch(item.Name, @"\A(?:scripts\\[a-z-]+\.ps1|docker-compose(?:\.staging)?\.yml)\z") ||
                !Regex.IsMatch(item.Value.GetString() ?? "", @"\A[A-F0-9]{64}\z")) throw new InvalidDataException();
        }
        foreach (var item in hashes.EnumerateObject())
        {
            try
            {
                var path = Path.Combine(root, item.Name.Replace('\\',Path.DirectorySeparatorChar));
                using var file = File.OpenRead(path);
                if (Convert.ToHexString(SHA256.HashData(file)) == item.Value.GetString()) continue;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return "Review required • " + item.Name.Split('\\').Last() + " changed or missing";
        }
        return "";
    }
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
