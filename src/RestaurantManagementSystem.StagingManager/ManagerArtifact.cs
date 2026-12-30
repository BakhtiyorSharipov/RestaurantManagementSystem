using System.Net.Http;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace Rms.Staging;

internal record ManagerArtifact(long Id, long Size, string Hash)
{
    private const int ArchiveLimit = 128 * 1024 * 1024;
    private const int ExecutableLimit = 160 * 1024 * 1024;
    internal static ManagerArtifact Select(BuildInfo build, string body)
    {
        if (!build.Ready || !BuildInfo.ValidSha(build.Sha)) throw new InvalidDataException();
        using var json = JsonDocument.Parse(body, new JsonDocumentOptions { AllowDuplicateProperties = false });
        var files = json.RootElement.GetProperty("artifacts").EnumerateArray()
            .Where(x => x.GetProperty("name").GetString() == "RMS-Staging-Manager").ToArray();
        if (files.Length != 1) throw new InvalidDataException("Expected one Staging Manager artifact.");
        var file = files[0];
        var run = file.GetProperty("workflow_run");
        var digest = file.GetProperty("digest").GetString() ?? "";
        var id = file.GetProperty("id").GetInt64();
        var size = file.GetProperty("size_in_bytes").GetInt64();
        if (id <= 0 || size is <= 0 or > ArchiveLimit || file.GetProperty("expired").GetBoolean() ||
            run.GetProperty("id").GetInt64() != build.Run || run.GetProperty("head_sha").GetString() != build.Sha ||
            run.GetProperty("head_branch").GetString() != "master" ||
            run.GetProperty("head_repository_id").GetInt64() != run.GetProperty("repository_id").GetInt64() ||
            digest.Length != 71 || !digest.StartsWith("sha256:", StringComparison.Ordinal) || !digest[7..].All(Uri.IsHexDigit))
            throw new InvalidDataException("Invalid or expired Manager artifact.");
        return new(id, size, digest[7..].ToUpperInvariant());
    }

    internal void Extract(Stream data, string target)
    {
        // Callers pass the stream they just wrote. Hash the whole download, not the remainder.
        data.Position = 0;
        if (data.Length != Size || Convert.ToHexString(SHA256.HashData(data)) != Hash)
            throw new InvalidDataException("Manager download failed integrity verification.");
        data.Position = 0;
        using var zip = new ZipArchive(data, ZipArchiveMode.Read, true);
        if (zip.Entries.Count != 1 || zip.Entries[0].FullName != "RMS-Staging-Manager.exe" ||
            zip.Entries[0].Length is <= 0 or > ExecutableLimit) throw new InvalidDataException("Unexpected Manager package.");
        using var input = zip.Entries[0].Open();
        using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        var buffer = new byte[81920];
        int count;
        while ((count = input.Read(buffer)) > 0)
        {
            if (output.Length + count > zip.Entries[0].Length) throw new InvalidDataException();
            output.Write(buffer, 0, count);
        }
        if (output.Length != zip.Entries[0].Length) throw new InvalidDataException();
        output.Flush(true);
    }
}

internal static class ManagerSwap
{
    internal static void Apply(string target, string candidate, string backup, Action refresh, Action verify, Action restore)
    {
        if (Path.Exists(backup)) throw new InvalidDataException("Review the existing rollback copy.");
        File.Replace(candidate, target, backup);
        try
        {
            refresh();
            verify();
        }
        catch (Exception failure)
        {
            var errors = new List<Exception> { failure };
            try { File.Replace(backup, target, candidate + ".failed"); }
            catch (Exception e) { errors.Add(e); }
            try { restore(); }
            catch (Exception e) { errors.Add(e); }
            if (errors.Count > 1) throw new AggregateException("Inspect Manager and scheduler backups.", errors);
            throw;
        }
    }
}

internal static class ScheduleResult
{
    internal static string Describe(int code) => code switch
    {
        0 => "OK",
        1 => "Operation failed. Check History and Docker.",
        2 => "Validation blocked. Review History, task pins and deployment records.",
        267009 => "Running",
        267011 => "No runs recorded",
        _ => $"Windows result 0x{code:X8}. Check Task Scheduler."
    };

    internal static string Explain(Exception error) => error switch
    {
        HttpRequestException => "GitHub unavailable. Check connectivity and API limits.",
        TimeoutException or OperationCanceledException => "Operation timed out. Check Docker, Git and network access.",
        UnauthorizedAccessException => "Access denied. Check the Windows account and file permissions.",
        FileNotFoundException or DirectoryNotFoundException => "Missing file. Check Git, Docker and the configured checkout.",
        InvalidDataException e when e.Message.StartsWith("Select your main", StringComparison.Ordinal) =>
            "This maintenance job needs master. Switch the development checkout to master.",
        InvalidDataException e when e.Message.StartsWith("Git ", StringComparison.Ordinal) ||
            e.Message.StartsWith("Dedicated checkout", StringComparison.Ordinal) ||
            e.Message.StartsWith("Install Git", StringComparison.Ordinal) ||
            e.Message.StartsWith("Master changed", StringComparison.Ordinal) => e.Message,
        InvalidDataException e when e.Message.StartsWith("Different file:", StringComparison.Ordinal) =>
            "Compose differs from Manager. Update Manager to the matching CI build.",
        InvalidDataException e when e.Message.StartsWith("Low space on ", StringComparison.Ordinal) ||
            e.Message is "Check Docker Desktop Linux engine." or "Check Staging services and checkout." or
                "Migration state uncertain. Inspect pending deployment." or "Staging frontend unavailable." or
                "Docker Compose 2.20 or newer is required." or "Running Staging images changed." => e.Message,
        InvalidDataException => "Validation failed. Review task pins, Docker health and local release records.",
        _ => "Operation failed. Check Docker and maintenance logs."
    };
}

internal static class UpdateAttempt
{
    internal static bool Due(string file, string sha, DateTime now)
    {
        if (!File.Exists(file)) return true;
        var info = new FileInfo(file);
        if (info.Attributes.HasFlag(FileAttributes.ReparsePoint) || info.Length > 64)
            throw new InvalidDataException("Review the Manager update attempt record.");
        return File.ReadAllText(file) != sha || now - info.LastWriteTimeUtc >= TimeSpan.FromHours(6);
    }
}

internal static class UpdateArchive
{
    // Each attempt saves the replaced executable and task XML, and is not written afterwards.
    // Keep the newest for rollback
    // and any folder with a .failed file, which marks a rollback that needs review.
    internal static void Prune(string folder, int keep)
    {
        var expired = new DirectoryInfo(folder).EnumerateDirectories()
            .Where(d => d.Name.Length == 32 && d.Name.All(Uri.IsHexDigit) &&
                !d.Attributes.HasFlag(FileAttributes.ReparsePoint))
            .OrderByDescending(d => d.LastWriteTimeUtc).Skip(keep)
            .Where(d => !d.EnumerateFiles("*.failed").Any());
        foreach (var directory in expired) directory.Delete(true);
    }
}

// Every CI build stamps a new revision, so compare sources to skip identical Manager downloads.
internal static class ManagerChanges
{
    // Inputs of the published Manager, including embedded Compose and legacy task templates.
    // ManagerChangesTests checks this list against the project files.
    private static readonly string[] Prefixes =
    [
        "src/RestaurantManagementSystem.StagingManager/",
        "src/RestaurantManagementSystem.Operations.Core/"
    ];
    private static readonly HashSet<string> Files = new(StringComparer.Ordinal)
    {
        "src/RestaurantManagementSystem.Manager.Core/DockerPaths.cs",
        "docker-compose.staging.yml",
        ".github/workflows/ci.yml",
        "scripts/install-staging-task.ps1", "scripts/install-nightly-backup.ps1", "scripts/install-image-retention.ps1",
        "scripts/update-staging.ps1", "scripts/deploy.ps1", "scripts/backup.ps1", "scripts/environment.ps1",
        "scripts/image-policy.ps1", "scripts/nightly-backup.ps1", "scripts/backup-policy.ps1",
        "scripts/staging-retention.ps1", "scripts/image-retention.ps1"
    };
    // GitHub truncates the compare file list at 300 entries.
    private const int CompareLimit = 300;

    internal static bool Affects(string path) =>
        Files.Contains(path) || Prefixes.Any(p => path.StartsWith(p, StringComparison.Ordinal));

    // Returns false only when GitHub proves no Manager input changed. Anything unclear means download.
    internal static bool Changed(string compareJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(compareJson, new JsonDocumentOptions { AllowDuplicateProperties = false });
            var root = doc.RootElement;
            var status = root.GetProperty("status").GetString();
            if (status == "identical") return false;
            var files = root.GetProperty("files");
            if (status != "ahead" || files.GetArrayLength() is 0 or >= CompareLimit) return true;
            foreach (var file in files.EnumerateArray())
                foreach (var name in new[] { "filename", "previous_filename" })
                    if (file.TryGetProperty(name, out var value) && (value.ValueKind != JsonValueKind.String || Affects(value.GetString()!)))
                        return true;
            return false;
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return true; }
    }
}
