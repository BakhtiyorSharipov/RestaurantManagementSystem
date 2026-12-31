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
        using var input = typeof(OperationsPolicy).Assembly.GetManifestResourceStream("approved/" + name)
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
        if (root.StartsWith(@"\\") || (File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0 ||
            !File.Exists(Path.Combine(root,".git","HEAD")))
            throw new InvalidDataException("Select your main local master checkout.");
    }

    // GitHub CLI tokens are ASCII word characters. Anything else is ignored and requests stay anonymous.
    internal static string? GitHubToken(string output)
    {
        var token = output.Trim();
        return Regex.IsMatch(token, @"\A[A-Za-z0-9_]{20,255}\z") ? token : null;
    }

    // Record why a deployment stopped. Messages are our own checks or a filtered Docker error line.
    internal static string FailureLine(Exception error)
    {
        var reason = error switch
        {
            IOException or InvalidDataException or TimeoutException or System.Net.Http.HttpRequestException => error.Message,
            _ => error.GetType().Name
        };
        reason = Regex.Replace(reason.ReplaceLineEndings(" "), @"(?i)\b(password|passwd|token|secret|authorization|bearer|apikey)\b\S*", "$1=[redacted]").Trim();
        if (reason.Length > 240) reason = reason[..240];
        return "Native Staging operation failed: " + (reason.Length > 0 ? reason : error.GetType().Name);
    }

    // Never show transcript headers, encoded launchers, environment data or raw stack traces.
    internal static string? Progress(string line)
    {
        line = line.Trim();
        if (line.StartsWith("Native Staging operation failed", StringComparison.Ordinal))
            return line.Length <= 360 && !Regex.IsMatch(line, @"(?i)password|token|secret|authorization|apikey|connectionstring|bearer|\.env")
                ? line : "Native Staging operation failed.";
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
        if (line.StartsWith("PS>TerminatingError") || line.StartsWith(">> TerminatingError")) return "PowerShell error. Inspect the local Staging transcript.";
        return null;
    }
}
