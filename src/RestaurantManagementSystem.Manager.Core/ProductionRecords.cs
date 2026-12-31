using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RestaurantManagementSystem.Manager.Core;

public sealed record BackupRow(string Date, string Kind, string Size);
public sealed record RollbackPair(Version Previous, string Api, string Client);

public sealed class ProductionRecords(string storage)
{
    public string Logs => Path.Combine(storage + "-Logs", "Production");
    public string Backups => Path.Combine(storage + "-Backups", "Production");
    private static readonly string[] Files = ["database.dump", "uploads.tar.gz", "images.txt"];

    public static void Regular(string path)
    {
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException();
    }

    private static void DirectoryCheck(string path)
    {
        Regular(Path.GetDirectoryName(path)!);
        Regular(path);
    }

    public bool Pending
    {
        get
        {
            DirectoryCheck(Logs);
            try { File.GetAttributes(Path.Combine(Logs, "pending-release.json")); return true; }
            catch (FileNotFoundException) { return false; }
        }
    }

    public static JsonElement Read(string path, long max = 8192)
    {
        Regular(path);
        if (new FileInfo(path).Length > max) throw new InvalidDataException();
        using var doc = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { AllowDuplicateProperties = false });
        return doc.RootElement.Clone();
    }

    private static bool ValidId(string id) => DateTime.TryParseExact(id, "yyyy-MM-dd_HH-mm-ss-fff",
        CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    private static long Size(string path)
    {
        Regular(path);
        var length = new FileInfo(path).Length;
        return length > 0 ? length : throw new InvalidDataException();
    }

    public void RecordManual(string folder, bool supportsManual)
    {
        var id = Path.GetFileName(folder);
        if (!ValidId(id) || folder != Path.Combine(Backups, id)) throw new InvalidDataException();
        DirectoryCheck(Backups);
        Regular(folder);
        var items = Directory.GetFileSystemEntries(folder);
        if (items.Length != Files.Length || items.Any(x => !Files.Contains(Path.GetFileName(x))))
            throw new InvalidDataException();
        var hashes = new Dictionary<string, string>();
        foreach (var name in Files)
        {
            var path = Path.Combine(folder, name);
            Size(path);
            using var stream = File.OpenRead(path);
            hashes[name] = Convert.ToHexString(SHA256.HashData(stream));
        }
        if (!supportsManual) return;
        using var receipt = new FileStream(Path.Combine(folder, "rms-backup.json"), FileMode.CreateNew);
        JsonSerializer.Serialize(receipt, new { schema = 1, environment = "Production", id, kind = "Manual", hashes });
    }

    public BackupRow[] History()
    {
        if (!Directory.Exists(Backups)) return [];
        DirectoryCheck(Backups);
        var rows = new List<BackupRow>();
        foreach (var directory in Directory.GetDirectories(Backups).OrderDescending(StringComparer.Ordinal))
        {
            var id = Path.GetFileName(directory);
            if (!ValidId(id)) continue;
            long size = 0;
            var kind = "Manual / untracked";
            try
            {
                Regular(directory);
                size = Files.Sum(name => Size(Path.Combine(directory, name)));
                var path = Path.Combine(directory, "rms-backup.json");
                if (Path.Exists(path))
                {
                    var meta = Read(path);
                    if (meta.GetProperty("schema").GetInt32() != 1 ||
                        meta.GetProperty("environment").GetString() != "Production" ||
                        meta.GetProperty("id").GetString() != id ||
                        meta.GetProperty("kind").GetString() is not ("Nightly" or "PreRelease" or "Manual"))
                        throw new InvalidDataException();
                    foreach (var name in Files)
                        if (!Regex.IsMatch(meta.GetProperty("hashes").GetProperty(name).GetString() ?? "", @"\A[a-fA-F0-9]{64}\z"))
                            throw new InvalidDataException();
                    kind = meta.GetProperty("kind").GetString()!;
                }
            }
            catch (Exception e) when (e is not OutOfMemoryException) { kind = "Incomplete"; }
            rows.Add(new(id[..10] + " " + id[11..19].Replace('-', ':'), kind, $"{size / 1048576d:N2} MiB"));
        }
        return rows.ToArray();
    }

    public RollbackPair Rollback(Version current)
    {
        if (Pending || Path.Exists(Path.Combine(Logs, $"rollback-{current}.json"))) throw new InvalidDataException();
        var record = Read(Path.Combine(Logs, $"release-{current}.json"), 1024 * 1024);
        var before = record.GetProperty("migrationsBefore").GetString();
        if (string.IsNullOrWhiteSpace(before) || before != record.GetProperty("migrationsAfter").GetString() ||
            record.GetProperty("environment").GetString() != "Production" ||
            record.GetProperty("version").GetString() != current.ToString() ||
            !Regex.IsMatch(record.GetProperty("commit").GetString() ?? "", @"\A[a-f0-9]{40}\z") ||
            ReleasePolicy.ParseVersion(record.GetProperty("previous").GetString()) is not { } previous || previous >= current)
            throw new InvalidDataException();
        string Image(string name)
        {
            var id = record.GetProperty("previousImages").GetProperty(name).GetString() ?? "";
            return Regex.IsMatch(id, @"\Asha256:[a-f0-9]{64}\z") ? id : throw new InvalidDataException();
        }
        return new(previous, Image("api"), Image("client"));
    }

    public static string? Alert(string line)
    {
        var date = Regex.Match(line, @"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d");
        if (!date.Success) return null;
        var http = Regex.Match(line, "HTTP/[0-9.]+\" (5[0-9]{2}) ");
        if (http.Success) return $"{date.Value} UTC   HTTP {http.Groups[1].Value}";
        var severity = Regex.Match(line, @"(?:\[|\s)(fail|error|fatal|panic|warn|warning|exception|critical)(?:\]|:|\s)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return severity.Success ? $"{date.Value} UTC   {severity.Groups[1].Value.ToUpperInvariant()}" : null;
    }

    public static string? NightlyEvent(string file)
    {
        Regular(file);
        using var stream = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        stream.Position = Math.Max(0, stream.Length - 65536);
        using var reader = new StreamReader(stream);
        var lines = reader.ReadToEnd().Split('\n').TakeLast(61).ToArray();
        var index = Array.FindLastIndex(lines, s =>
            s.StartsWith("Nightly maintenance failed") || s.StartsWith("Nightly backup recorded") ||
            s.StartsWith("Validated nightly backup already exists"));
        if (index < 0) return null;
        var line = lines[index];
        if (!line.StartsWith("Nightly maintenance failed"))
        {
            // Warnings are written just before the recorded line of the same run.
            var warnings = lines.Take(index).Reverse().TakeWhile(s => s.StartsWith("Nightly warning: ")).ToArray();
            return warnings.Any(s => s.Contains("Damaged backup folder"))
                ? "Backup recorded, but a damaged older backup folder was found. Preserve it and check Backup history."
                : warnings.Any(s => s.Contains("Rotation skipped"))
                    ? "Backup recorded. Old backups were kept because the PC date and time look wrong. Check the clock."
                    : "Nightly backup recorded";
        }
        return line switch
        {
            _ when line.Contains("USB") => "Check the external backup drive and verify copies in Backup history.",
            _ when line.Contains("Docker engine unavailable") || line.Contains("(Engine)") =>
                "Docker is unavailable. Check Docker Desktop and the signed-in account.",
            _ when line.Contains("Less than 10 GiB") => "The backup drive needs at least 10 GiB free. Delete unneeded files or copy old backups to USB.",
            _ when line.Contains("(Pending)") => "An update did not finish. Open Manager to resolve the interrupted update.",
            _ when Regex.IsMatch(line, @"\((Container|Health|Exited|Start|Volume|Identity)\)") =>
                "A restaurant service is not healthy. Open Manager Overview and use Recover, then retry the backup.",
            _ when line.Contains("Backup validation failed") => "Backup validation failed. Preserve the files and investigate.",
            _ => "Nightly maintenance failed. Check the local backup log and Windows task."
        };
    }

    public IEnumerable<string> Events()
    {
        DirectoryCheck(Logs);
        foreach (var line in RestaurantManagementSystem.Operations.Core.AgentJournal.Recent(storage)) yield return line;
        foreach (var file in new DirectoryInfo(Logs).GetFiles().OrderByDescending(x => x.LastWriteTime))
        {
            var match = Regex.Match(file.Name, @"^(release|rollback)-(\d+\.\d+\.\d+)\.json$");
            if (match.Success) yield return $"{file.LastWriteTime:g}   {match.Groups[1]} record   {match.Groups[2]}";
            else if (file.Name == "pending-release.json") yield return "Pending deployment - inspect before continuing";
            else if (Regex.IsMatch(file.Name, @"^backup-\d{4}-\d\d-\d\d\.log$") && NightlyEvent(file.FullName) is { } message)
                yield return $"{file.LastWriteTime:g}   {message}";
        }
    }
}