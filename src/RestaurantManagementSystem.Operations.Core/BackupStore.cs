using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

namespace RestaurantManagementSystem.Operations.Core;

public sealed record BackupSnapshot(string Id, string Kind, string Folder, string Hash, Dictionary<string, string> Files);

public static class BackupStore
{
    private const string Receipt = "rms-backup.json";
    private static readonly string[] Names = ["database.dump", "uploads.tar.gz", "images.txt"];

    internal static void Regular(string path)
    {
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException();
    }

    internal static void Folder(string path)
    {
        for (var dir = new DirectoryInfo(path); dir != null; dir = dir.Parent) Regular(dir.FullName);
    }

    internal static string Digest(string path)
    {
        Regular(path);
        using var file = File.OpenRead(path);
        if (file.Length == 0) throw new InvalidDataException();
        return Convert.ToHexString(SHA256.HashData(file));
    }

    internal static void Write(string path, string content, bool replace = false)
    {
        Folder(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N");
        using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            stream.Write(System.Text.Encoding.UTF8.GetBytes(content));
            stream.Flush(true);
        }
        if (replace && File.Exists(path))
        {
            Regular(path);
            File.Replace(temp, path, null);
        }
        else File.Move(temp, path);
    }

    private static bool Valid(string id) => DateTime.TryParseExact(id, "yyyy-MM-dd_HH-mm-ss-fff",
        CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    private static Dictionary<string, string> Hashes(string folder, bool recorded)
    {
        Folder(folder);
        if (!Valid(Path.GetFileName(folder)) || Directory.GetFileSystemEntries(folder).Length != (recorded ? 4 : 3))
            throw new InvalidDataException();
        return Names.ToDictionary(name => name, name => Digest(Path.Combine(folder, name)));
    }

    internal static BackupSnapshot Publish(string folder, string kind)
    {
        if (kind is not ("Manual" or "Nightly" or "PreRelease")) throw new InvalidDataException();
        var hashes = Hashes(folder, false);
        Write(Path.Combine(folder, Receipt), JsonSerializer.Serialize(new
        { schema = 1, environment = "Production", id = Path.GetFileName(folder), kind, hashes }));
        return Verify(folder);
    }

    public static BackupSnapshot Verify(string folder)
    {
        var hashes = Hashes(folder, true);
        var path = Path.Combine(folder, Receipt);
        Regular(path);
        if (new FileInfo(path).Length > 8192) throw new InvalidDataException();
        using var stream = File.OpenRead(path);
        using var reader = new StreamReader(stream);
        using var doc = JsonDocument.Parse(reader.ReadToEnd(), new JsonDocumentOptions { AllowDuplicateProperties = false });
        var data = doc.RootElement;
        var kind = data.GetProperty("kind").GetString();
        var id = Path.GetFileName(folder);
        if (data.GetProperty("schema").GetInt32() != 1 || data.GetProperty("environment").GetString() != "Production" ||
            data.GetProperty("id").GetString() != id || kind is not ("Manual" or "Nightly" or "PreRelease") ||
            hashes.Any(p => data.GetProperty("hashes").GetProperty(p.Key).GetString() != p.Value))
            throw new InvalidDataException();
        return new(id, kind, folder, Digest(path), hashes);
    }

    // Strict by default. With a damaged list, invalid folders are skipped and named so they can be reported and kept.
    internal static BackupSnapshot[] List(string root, List<string>? damaged = null)
    {
        Folder(root);
        return Directory.GetDirectories(root).Where(x => Valid(Path.GetFileName(x)) && File.Exists(Path.Combine(x, Receipt)))
            .OrderDescending(StringComparer.Ordinal).Select(folder =>
            {
                if (damaged == null) return Verify(folder);
                try { return Verify(folder); }
                catch (Exception error) when (error is IOException or InvalidDataException or JsonException
                    or KeyNotFoundException or UnauthorizedAccessException)
                {
                    damaged.Add(Path.GetFileName(folder));
                    return null;
                }
            }).OfType<BackupSnapshot>().ToArray();
    }

    internal static BackupSnapshot Copy(BackupSnapshot source, string target)
    {
        Folder(target);
        var path = Path.Combine(target, source.Id);
        if (!Directory.Exists(path))
        {
            var temp = Directory.CreateDirectory(Path.Combine(target, ".partial-" + Guid.NewGuid().ToString("N"))).FullName;
            var staged = Directory.CreateDirectory(Path.Combine(temp, source.Id)).FullName;
            foreach (var name in Names.Append(Receipt))
                File.Copy(Path.Combine(source.Folder, name), Path.Combine(staged, name));
            if (Verify(staged).Hash != source.Hash) throw new InvalidDataException();
            Directory.Move(staged, path);
            Directory.Delete(temp);
        }
        var copy = Verify(path);
        return copy.Hash == source.Hash ? copy : throw new InvalidDataException();
    }

    // Removes only the files a backup writes; anything unexpected keeps the folder for review.
    internal static void Discard(string folder)
    {
        try
        {
            foreach (var name in Names.Append(Receipt))
            {
                var path = Path.Combine(folder, name);
                if (File.Exists(path)) File.Delete(path);
            }

            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
                Directory.Delete(folder);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Cleanup must never hide the original failure.
        }
    }

    private static DateTime Stamp(string id) =>
        DateTime.ParseExact(id[..23], "yyyy-MM-dd_HH-mm-ss-fff", System.Globalization.CultureInfo.InvariantCulture);

    internal static void Expire(BackupSnapshot old)
    {
        if (Verify(old.Folder).Hash != old.Hash) throw new InvalidDataException();
        foreach (var name in Names.Append(Receipt)) File.Delete(Path.Combine(old.Folder, name));
        Directory.Delete(old.Folder);
    }

    public const int KeepNightly = 5;
    public const int KeepPreRelease = 3;
    // "Back up now" in Manager and Setup's own backups. Without a limit they would pile up for years.
    public const int KeepManual = 5;

    // Damaged folders are never counted or deleted. Returns false without deleting anything when the
    // backup just created is not the newest of its kind, which means the PC clock went backwards.
    // Each removed backup is added to removed, so the caller can log it. Backups dated more than a
    // day ahead (made while the clock was wrong) are kept, named in futureDated, and left out of
    // both the newest check and the counts, so one wrong date cannot stop rotation for good.
    internal static bool Rotate(string folder, string? created = null, List<string>? damaged = null,
        List<string>? removed = null, List<string>? futureDated = null, DateTime? now = null)
    {
        var limit = (now ?? DateTime.Now).AddDays(1);
        var listed = List(folder, damaged);
        var future = listed.Where(x => Stamp(x.Id) > limit).ToArray();
        futureDated?.AddRange(future.Select(x => x.Id));
        var all = listed.Except(future).ToArray();
        if (created != null)
        {
            var kind = all.FirstOrDefault(x => x.Id == created)?.Kind;
            if (kind == null || all.First(x => x.Kind == kind).Id != created) return false;
        }
        foreach (var old in all.Where(x => x.Kind == "Nightly").Skip(KeepNightly)
            .Concat(all.Where(x => x.Kind == "PreRelease").Skip(KeepPreRelease))
            .Concat(all.Where(x => x.Kind == "Manual").Skip(KeepManual)))
        {
            Expire(old);
            removed?.Add($"{old.Kind} {old.Id}");
        }
        return true;
    }
}
