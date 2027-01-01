using System.Formats.Tar;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;

namespace RestaurantManagementSystem.Operations.Core;

public sealed partial class Lifecycle
{
    private string VolumeHelper(bool restore) =>
        Id(Run("create", "--pull=never", "--network", "none", "--entrypoint", "sleep", "--mount",
            $"type=volume,source={Uploads},target=/files" + (restore ? "" : ",readonly"),
            HelperImage, "3600"));

    // The database image already has tar, gzip and sha256sum, so no extra image is needed.
    public const string HelperImage = "postgres:16-alpine";

    private void CheckTransfer(string id, string path, string expected) =>
        Require(Run("exec", id, "sha256sum", path).Split(' ')[0].ToUpperInvariant() == expected);

    public BackupSnapshot Backup(string version, string kind)
    {
        report("Creating and validating a database and uploads backup…");
        Space(storage);
        BackupStore.Folder(storage + "-Backups");
        Directory.CreateDirectory(Backups);
        BackupStore.Folder(Backups);
        var db = Inspect(version, Service.Database);
        Inspect(version, Service.Api);
        string folder;
        for (var attempt = 0; ; attempt++)
        {
            folder = Path.Combine(Backups, DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss-fff", CultureInfo.InvariantCulture));
            if (!Path.Exists(folder)) break;
            if (attempt >= 10) throw new IOException();
            Thread.Sleep(5);
        }
        Directory.CreateDirectory(folder);
        try
        {
            var dump = Path.Combine(folder, "database.dump");
            var file = $"/tmp/rms-{Guid.NewGuid():N}.dump";
            try
            {
                Run("exec", db, "sh", "-c", "exec pg_dump -U \"$POSTGRES_USER\" -d \"$POSTGRES_DB\" -Fc -f \"$1\"", "sh", file);
                Run("exec", db, "pg_restore", "--list", file);
                Run("cp", $"{db}:{file}", dump);
                CheckTransfer(db, file, BackupStore.Digest(dump));
            }
            finally { Run("exec", db, "rm", "-f", file); }

            var helper = VolumeHelper(false);
            try
            {
                Run("start", helper);
                Run("exec", helper, "tar", "-czf", "/tmp/uploads.tgz", "-C", "/files", ".");
                Run("exec", helper, "gzip", "-t", "/tmp/uploads.tgz");
                var archive = Path.Combine(folder, "uploads.tar.gz");
                Run("cp", $"{helper}:/tmp/uploads.tgz", archive);
                CheckTransfer(helper, "/tmp/uploads.tgz", BackupStore.Digest(archive));
                CheckArchive(archive);
            }
            finally { Run("rm", "-f", helper); }
            var metadata = Compose(version, "images");
            CheckMetadata(metadata);
            BackupStore.Write(Path.Combine(folder, "images.txt"), metadata);
            return BackupStore.Publish(folder, kind);
        }
        catch
        {
            // A half-written folder has no receipt, so rotation would never remove it, and the
            // 15-minute retries could pile up many of them in one day.
            BackupStore.Discard(folder);
            throw;
        }
    }

    internal static void CheckMetadata(string text)
    {
        var names = Lines(text).Select(line => Regex.Split(line.Trim(), @"\s+")[0]).ToArray();
        foreach (var name in new[] { "rms-db", "rms-api", "rms-client" }) Require(names.Contains(name));
    }

    public static Dictionary<string, string> CheckArchive(string path)
    {
        var files = new Dictionary<string, string>();
        var names = new HashSet<string>();
        using var source = File.OpenRead(path);
        using var gzip = new GZipStream(source, CompressionMode.Decompress);
        using var tar = new TarReader(gzip);
        while (tar.GetNextEntry() is { } entry)
        {
            Require(entry.EntryType is TarEntryType.Directory or TarEntryType.RegularFile or TarEntryType.V7RegularFile &&
                Regex.IsMatch(entry.Name, @"\A\./[A-Za-z0-9_./-]*\z") && !entry.Name.Contains("//") &&
                !entry.Name[2..].Split('/').Any(part => part is ".." or ".") && names.Add(entry.Name.TrimEnd('/')));
            if (entry.EntryType != TarEntryType.Directory)
            {
                Require(!entry.Name.EndsWith('/'));
                files.Add(entry.Name, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(entry.DataStream ?? Stream.Null)));
            }
        }
        Require(names.Count > 0);
        gzip.CopyTo(Stream.Null);
        return files;
    }

    internal static BackupSnapshot Source(string folder, string digest)
    {
        Require(Path.IsPathFullyQualified(folder) && Path.GetFullPath(folder) == folder && !folder.StartsWith(@"\\"));
        var copy = BackupStore.Verify(folder);
        Require(copy.Hash == digest);
        CheckMetadata(File.ReadAllText(Path.Combine(folder, "images.txt")));
        CheckArchive(Path.Combine(folder, "uploads.tar.gz"));
        return copy;
    }

    private void Restore(ReleasePlan plan, BackupSnapshot copy, string db)
    {
        report("Restoring the verified backup on the empty server…");
        Compose(plan.Version, "run", "--rm", "--no-deps", "-T", "--pull", "never", "--entrypoint", "/bin/true", "api");
        OwnedVolume(Uploads, "restaurant_uploads");
        var helper = VolumeHelper(true);
        try
        {
            Run("start", helper);
            Require(Run("exec", helper, "ls", "-A", "/files") == "");
            var path = Path.Combine(copy.Folder, "uploads.tar.gz");
            using var locked = File.OpenRead(path);
            Require(BackupStore.Digest(path) == copy.Files["uploads.tar.gz"]);
            var expected = CheckArchive(path);
            Run("cp", path, helper + ":/tmp/uploads.tgz");
            CheckTransfer(helper, "/tmp/uploads.tgz", copy.Files["uploads.tar.gz"]);
            Run("exec", helper, "gzip", "-t", "/tmp/uploads.tgz");
            Run("exec", helper, "tar", "-xzf", "/tmp/uploads.tgz", "-C", "/files");
            foreach (var file in expected) CheckTransfer(helper, "/files/" + file.Key, file.Value);
        }
        finally { Run("rm", "-f", helper); }
        var tmp = $"/tmp/rms-{Guid.NewGuid():N}.dump";
        try
        {
            Run("cp", Path.Combine(copy.Folder, "database.dump"), db + ":" + tmp);
            CheckTransfer(db, tmp, copy.Files["database.dump"]);
            Run("exec", db, "pg_restore", "--exit-on-error", "--single-transaction", "--no-owner", "--no-privileges", "-U", "rms", "-d", "restaurant", tmp);
        }
        finally { Run("exec", db, "rm", "-f", tmp); }
        plan.CheckPrefix(History(db));
        var tables = Lines(Sql(db, "SELECT tablename FROM pg_tables WHERE schemaname='public'"));
        foreach (var table in "categories employees expense_categories expenses order_items order_item_options order_number_counters orders payments product_options products restaurant_settings".Split(' '))
            Require(tables.Contains(table));
    }

    [SupportedOSPlatform("windows")]
    public void Nightly() => NightlyCore(DateTime.Now, item => ExternalCopies.Windows(storage).Execute("Nightly", source: item));

    [SupportedOSPlatform("windows")]
    public string ScheduledBackup(TimeOnly at, Action<Action<string>>? rotateStaging) =>
        NightlyCore(DateTime.Now, item => ExternalCopies.Windows(storage).Execute("Nightly", source: item),
            at, rotateStaging != null, rotateStaging);

    internal string NightlyCore(DateTime now, Action<BackupSnapshot> external, TimeOnly? at = null,
        bool rotate = true, Action<Action<string>>? rotateStaging = null)
    {
        var today = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var log = Path.Combine(Logs, $"backup-{today}.log");
        var marker = Path.Combine(Logs, "nightly-complete.txt");
        var site = AgentRegistration.ReadRelease(root, storage);
        BackupStore.Folder(Logs);
        if (TimeOnly.FromDateTime(now) < (at ?? new TimeOnly(2, 0))) return "Before backup time";
        var mode = rotate ? " retention" : " backup";
        if (File.Exists(marker))
        {
            BackupStore.Regular(marker);
            var hint = new FileInfo(marker).Length < 128 ? File.ReadAllText(marker) : "";
            if (Regex.IsMatch(hint, @"\A" + today + @"_\d\d-\d\d-\d\d-\d{3}" + mode + @"\z") &&
                new[] { "database.dump", "uploads.tar.gz", "images.txt", "rms-backup.json" }
                    .All(name => File.Exists(Path.Combine(Backups, hint[..23], name)))) return "Already recorded today";
        }
        if (File.Exists(log)) BackupStore.Regular(log);
        var failure = "Local checks failed";
        var damaged = new List<string>();
        try
        {
            var item = BackupStore.List(Backups, damaged).FirstOrDefault(x => x.Kind == "Nightly" && x.Id.StartsWith(today + "_", StringComparison.Ordinal));
            if (item == null)
            {
                failure = "Docker engine unavailable";
                for (int attempt = 0; ; attempt++)
                {
                    try { Engine(); break; }
                    catch (Exception error) when (attempt < 2 && error is IOException or TimeoutException)
                    {
                        Thread.Sleep(attempt == 0 ? 3000 : 8000);
                    }
                }
                failure = "Backup failed";
                item = Backup(site.Version, "Nightly");
            }
            Require(item.Id.StartsWith(today + "_", StringComparison.Ordinal));
            // Local rotation runs before the USB copy: an unplugged drive must not stop old local
            // backups from expiring, or the disk fills until backups and updates fail.
            failure = "Backup validation failed";
            var notes = new List<string>();
            var removed = new List<string>();
            var future = new List<string>();
            if (rotate && !BackupStore.Rotate(Backups, item.Id, new List<string>(), removed, future, now))
                notes.Add("Rotation skipped: a newer backup exists. Check the PC date and time");
            // Written at once, so the log shows what was deleted even if a later step fails.
            foreach (var entry in removed) File.AppendAllText(log, $"Nightly removed expired backup: {entry}\n");
            foreach (var folder in future) notes.Add($"Backup dated in the future kept for review: {folder}. Check the PC date and time");
            failure = "USB backup incomplete";
            external(item);
            failure = "Backup validation failed";
            if (rotateStaging != null)
            {
                // Staging is the developer's test copy: its problems are reported as a warning and
                // never fail the Production backup. Each removal is logged as it happens.
                try { rotateStaging(line => File.AppendAllText(log, $"Nightly removed: {line}\n")); }
                catch (Exception error) { notes.Add("Staging cleanup failed: " + LocalCommands.Summary(error.Message)); }
            }
            foreach (var folder in damaged.Distinct()) notes.Add($"Damaged backup folder kept for review: {folder}");
            BackupStore.Write(marker, item.Id + mode, true);
            foreach (var note in notes) File.AppendAllText(log, $"Nightly warning: {note}\n");
            File.AppendAllText(log, $"Nightly backup recorded: {item.Id}\n");
            return "Nightly backup recorded " + item.Id + (notes.Count > 0 ? ". " + string.Join(". ", notes) : "");
        }
        catch (Exception error)
        {
            var detail = error switch
            {
                OperationFailure f => f.Reason.ToString(),
                IOException or InvalidDataException or TimeoutException => LocalCommands.Summary(error.Message),
                _ => ""
            };
            // InvalidDataException's default text carries no information.
            if (detail.StartsWith("Exception of type", StringComparison.Ordinal)) detail = "";
            File.AppendAllText(log, $"Nightly maintenance failed: {failure}" + (detail.Length > 0 ? $" ({detail})" : "") + "\n");
            throw;
        }
    }
}
