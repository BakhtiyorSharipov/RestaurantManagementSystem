using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Security.Cryptography;

namespace Rms.Staging;

internal record BuildInfo(string Sha, string Status, long? Run)
{
    internal bool Ready => Status == "success" && Run > 0;
    internal const string Repo = "BakhtiyorSharipov/RestaurantManagementSystem";
    internal static bool ValidSha(string? value) => Regex.IsMatch(value ?? "", @"\A[a-f0-9]{40}\z");

    internal static BuildInfo Parse(string head, string runs)
    {
        using var commit = JsonDocument.Parse(head);
        using var ci = JsonDocument.Parse(runs);
        var sha = commit.RootElement.GetProperty("sha").GetString();
        if (!ValidSha(sha)) throw new InvalidDataException();
        var list = ci.RootElement.GetProperty("workflow_runs");
        if (list.GetArrayLength() == 0 || list[0].GetProperty("head_sha").GetString() != sha)
            return new(sha!, "waiting for CI", null);
        var run = list[0];
        string? Value(string name) => run.GetProperty(name).GetString();
        if (Value("head_branch") != "master" || Value("event") != "push" ||
            run.GetProperty("head_repository").GetProperty("full_name").GetString() != Repo)
            throw new InvalidDataException();
        var state = Value("status");
        var status = state == "completed" ? Value("conclusion") : state == "success" ? null : state;
        return new(sha!, status ?? "unknown", run.GetProperty("id").GetInt64());
    }
}

internal static class OperationsPolicy
{
    internal static bool Version(string? value) => Regex.IsMatch(value ?? "", @"\A[0-9]+\.[0-9]+\.[0-9]+\z");

    // Only approve files that shipped with this build. Git can convert LF to CRLF on checkout.
    internal static string VerifiedHash(string root, string name)
    {
        name = name.Replace('\\','/');
        var resource = name switch
        {
            "scripts/install-staging-task.ps1" => "Staging.template",
            "scripts/install-image-retention.ps1" => "Images.template",
            "scripts/install-nightly-backup.ps1" => "Backup.template",
            _ => "approved/" + name
        };
        using var input = typeof(OperationsPolicy).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidDataException("Unknown task file.");
        var path = Path.Combine(root,name);
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Redirected task file.");
        var bytes = File.ReadAllBytes(path);
        using var buffer = new MemoryStream();
        input.CopyTo(buffer);
        static string Normalize(byte[] data) => new UTF8Encoding(false,true).GetString(data).Replace("\r\n","\n");
        if (Normalize(bytes) != Normalize(buffer.ToArray()))
            throw new InvalidDataException($"Different file: {name}. Review master and use the matching Manager artifact.");
        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    internal static void CheckRoot(string root)
    {
        CheckWorkspace(root);
        if (File.ReadAllText(Path.Combine(root,".git","HEAD")).Trim() != "ref: refs/heads/master")
            throw new InvalidDataException("Select your main local master checkout.");
    }

    // Scheduled backups and retention read only untracked local settings and pinned Compose files here,
    // so any checked-out branch is allowed. A changed tracked Compose file still fails its pin.
    internal static void CheckWorkspace(string root)
    {
        if (root.StartsWith(@"\\") || (File.GetAttributes(Path.Combine(root,"scripts")) & FileAttributes.ReparsePoint) != 0 ||
            !File.Exists(Path.Combine(root,".git","HEAD")))
            throw new InvalidDataException("Select your main local master checkout.");
    }

    // GitHub CLI tokens are ASCII word characters. Anything else is ignored and requests stay anonymous.
    internal static string? GitHubToken(string output)
    {
        var token = output.Trim();
        return Regex.IsMatch(token, @"\A[A-Za-z0-9_]{20,255}\z") ? token : null;
    }

    internal static (string Arguments, string[] Files) RefreshPlan(Schedule job, string root, string arguments)
    {
        job.Check(root,arguments);
        var body = Encoding.Unicode.GetString(Convert.FromBase64String(arguments[Schedule.Prefix.Length..]));
        var match = Regex.Match(body,@"(?m)^\$(?:task|settings|config) = '(.+)' \| ConvertFrom-Json\r?$").Groups[1];
        using var doc = JsonDocument.Parse(match.Value.Replace("''","'"));
        var changes = new List<string>();
        var updated = match.Value;
        foreach (var pin in doc.RootElement.GetProperty("hashes").EnumerateObject())
        {
            var before = pin.Value.GetString()!;
            // The developer's Production compose file is local-only. Never reapprove it here.
            if (job.Id == Job.Backup && pin.Name == "docker-compose.yml")
            {
                using var local = File.OpenRead(Path.Combine(root,pin.Name));
                if (Convert.ToHexString(SHA256.HashData(local)) != before)
                    throw new InvalidDataException("Review local Production compose changes separately.");
                continue;
            }
            var after = VerifiedHash(root,pin.Name);
            if (after == before) continue;
            if (updated.Split(before).Length != 2) throw new InvalidDataException("Ambiguous task pins.");
            updated = updated.Replace(before,after);
            changes.Add($"{pin.Name}    {before[..8]} → {after[..8]}");
        }
        var next = body.Remove(match.Index,match.Length).Insert(match.Index,updated);
        var result = Schedule.Prefix + Convert.ToBase64String(Encoding.Unicode.GetBytes(next));
        if (job.Check(root,result) != "") throw new InvalidDataException("Task files changed during review.");
        return (result,changes.ToArray());
    }

    // Never show transcript headers, encoded launchers, environment data or raw stack traces.
    internal static string? Progress(string line)
    {
        line = line.Trim();
        if (line.Length > 360 || Regex.IsMatch(line,@"(?i)password|token|secret|authorization|apikey|connectionstring|encodedcommand|bearer|://|\.env")) return null;
        if (Regex.IsMatch(line,@"^(\[[1-5]/5\] |Pulling Staging |Both pulls completed|Validated backup: |Staging deployment verified: |Staging \d+\.\d+\.\d+ (already runs|->)|Skipping rolled-back commit|No update\.|Waiting for CI|\[(api|client)\] (Elapsed|Pull completed)|Back up Staging|Staging \(rms-staging\))"))
            return line;
        if (Regex.IsMatch(line,@"(?i)rollback blocked|rollback target differs|predates rollback")) return "Rollback blocked. Check image identities and migration history.";
        if (line.Contains("pending",StringComparison.OrdinalIgnoreCase)) return "Pending release. Inspect deployment records before retrying.";
        if (line.Contains("already running")) return "A deployment is already running.";
        if (line.Contains("Low space")) return "Insufficient disk space. Check C: and D:.";
        if (line.Contains("pull timed out") || line.Contains("pull failed")) return "Image pull failed. Check Docker, registry access and connection.";
        if (line.Contains("Migration state uncertain")) return "Migration state uncertain. Inspect database before retrying.";
        if (line.Contains("Application rolled back")) return "Application rolled back automatically. Check Staging health.";
        if (line.Contains("Automatic rollback blocked")) return "Automatic rollback blocked. Inspect containers, migrations and backup before retrying.";
        if (line.Contains("Unexpected running") || line.Contains("Mixed Staging")) return "Running image versions disagree with the Staging configuration.";
        if (line.Contains("Unexpected project")) return "Container belongs to another Compose project.";
        if (line.Contains("Local tag already exists")) return "Candidate tag exists. Review prior attempts before retrying.";
        if (line.Contains("Missing or ambiguous")) return "Check published image manifests for this commit.";
        if (line.Contains("Unexpected GitHub")) return "GitHub response failed repository or commit validation.";
        if (line.Contains("Master changed")) return "Master changed. Refresh and retry.";
        if (line=="Native Staging operation failed.") return line;
        if (line.StartsWith("PS>TerminatingError") || line.StartsWith(">> TerminatingError")) return "PowerShell error. Inspect the local Staging transcript.";
        return null;
    }
}
