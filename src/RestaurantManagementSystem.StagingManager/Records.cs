using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Rms.Staging;

internal record Records(string? Commit, string? Previous, bool Pending, string History, string Events)
{
    internal const string Logs = @"D:\RMS-Logs\Staging";
    private HashSet<string> Rejected { get; init; } = new(StringComparer.Ordinal);

    internal bool Blocks(BuildInfo? build) => build != null && Rejected.Contains(build.Sha);

    internal string RollbackWarning(string current, string target)
    {
        var revision = BuildInfo.ValidSha(Commit) ? $"commit {Commit![..8]}" : "this commit";
        return $"Roll Staging back from {current} to {target}?\n\n" +
            $"This will mark {revision} as rejected. Manager and automatic deployment will skip it. " +
            "To deploy again, merge a different commit into master and wait for CI to pass. " +
            "Rerunning CI on the same commit will not work.\n\n" +
            "Manager will back up Staging and replace only the API and frontend. The database stays in place.";
    }

    internal static Records Read(string version, string folder = Logs)
    {
        string? commit = null, previous = null;
        var history = new List<string>();
        var events = new List<string>();
        var pending = File.Exists(Path.Combine(folder,"pending.json"));
        if (!Directory.Exists(folder)) return new(null,null,pending,"No Staging records.","");
        var directory = new DirectoryInfo(folder);
        var releases = new HashSet<(string Version, string Commit)>();
        var rejected = new HashSet<(string Version, string Commit)>();
        var records = directory.EnumerateFiles("*.json")
            .Where(f => Regex.IsMatch(f.Name,@"^(release|rollback)-\d+\.\d+\.\d+\.json$"))
            .OrderByDescending(f => f.LastWriteTimeUtc).ToList();
        foreach (var file in records)
        {
            try
            {
                if (file.Length > 1024*1024 || file.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    throw new InvalidDataException();
                using var doc = JsonDocument.Parse(File.ReadAllText(file.FullName), new JsonDocumentOptions { AllowDuplicateProperties = false });
                string? Field(string name) => doc.RootElement.TryGetProperty(name,out var value) ? value.GetString() : null;
                var rollback = file.Name.StartsWith("rollback-");
                var from = Field(rollback ? "from" : "previous");
                var to = Field(rollback ? "to" : "version");
                var sha = Field(rollback ? "rejectedCommit" : "commit");
                if (!OperationsPolicy.Version(from) || !OperationsPolicy.Version(to) || !BuildInfo.ValidSha(sha)
                    || Field("environment") != "Staging" ||
                    file.Name != (rollback ? $"rollback-{from}.json" : $"release-{to}.json"))
                    throw new InvalidDataException();
                if (rollback && to == version) rejected.Add((from!, sha!));
                if (!rollback && from == version) releases.Add((to!, sha!));
                history.Add($"{file.LastWriteTime:g}    {(rollback ? "Rollback" : "Deploy")}    {from} → {to}    {(rollback ? "rejected " : "")}{sha![..8]}");
                if (!rollback && version == to)
                {
                    commit = sha;
                    if (!pending && !File.Exists(Path.Combine(folder,$"rollback-{version}.json")) &&
                        System.Version.Parse(from!) < System.Version.Parse(version) &&
                        !string.IsNullOrEmpty(Field("migrationsBefore")) && Field("migrationsBefore") == Field("migrationsAfter") &&
                        doc.RootElement.TryGetProperty("previousImages",out _)) previous = from;
                }
            }
            catch (Exception) { history.Add($"Review unreadable or incomplete record · {file.Name}"); }
        }
        foreach (var log in directory.EnumerateFiles("????-??-??.log").Where(f =>
            Regex.IsMatch(f.Name,@"^\d{4}-\d\d-\d\d\.log$")).OrderBy(f=>f.Name).TakeLast(3))
        {
            try
            {
                using var stream = new FileStream(log.FullName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
                stream.Position = Math.Max(0,stream.Length-131072);
                using var reader = new StreamReader(stream,Encoding.UTF8);
                if (stream.Position > 0) reader.ReadLine();
                var stamp = log.Name[..10];
                while (reader.ReadLine() is string line)
                {
                    var start = Regex.Match(line,@"^(?:Start time|Время начала): (\d{8})(\d\d)(\d\d)(\d\d)$");
                    if (start.Success) stamp = $"{log.Name[..10]} {start.Groups[2]}:{start.Groups[3]}:{start.Groups[4]}";
                    if (OperationsPolicy.Progress(line) is string safe) events.Add($"{stamp}   {safe}");
                }
            }
            catch (IOException) { events.Add($"Cannot read {log.Name}"); }
        }
        return new(commit,previous,pending,history.Count == 0 ? "No release receipts." : string.Join("\n",history.Take(40)),
            string.Join("\n",events.TakeLast(60)))
        {
            Rejected = rejected.Intersect(releases).Select(item => item.Commit).ToHashSet(StringComparer.Ordinal)
        };
    }
}
