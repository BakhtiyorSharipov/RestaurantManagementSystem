using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RestaurantManagementSystem.Operations.Core;

public enum ScheduledJob { Backup, Images }

public sealed record RestaurantSchedule(ScheduledJob Job)
{
    public bool Backup => Job == ScheduledJob.Backup;
    public string Name => Backup ? "RMS-Production-Backup" : "RMS-Image-Retention";
    public int Hour => Backup ? 2 : 3;
    public string Command => Backup ? "--nightly" : "--retention";
    public string Arguments(string pin) => Regex.IsMatch(pin, @"\A[A-F0-9]{64}\z")
        ? $"{Command} {pin}" : throw new InvalidDataException();

    public static RestaurantSchedule Parse(string[] args) => args switch
    {
        ["--nightly", _] => new(ScheduledJob.Backup),
        ["--retention", _] => new(ScheduledJob.Images),
        _ => throw new InvalidDataException()
    };

    public string[] RetentionArguments => Backup
        ? throw new InvalidOperationException("Nightly backup runs in the native Agent.")
        : [@"scripts\image-retention.ps1", "-Environment", "Production", "-Apply", "-Scheduled"];

    // Match Get-KitFiles. Include paths as well as content so swapping scripts invalidates the pin.
    private static string Digest(SortedDictionary<string,string> files)
    {
        var text = string.Join("\n", files.Select(pair => $"{pair.Value}  {pair.Key}"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    public static string PackagePin(byte[] verifiedKit, string root)
    {
        if (root is not (@"C:\RMS" or @"D:\RMS")) throw new InvalidDataException();
        using var zip = new ZipArchive(new MemoryStream(verifiedKit));
        var files = new SortedDictionary<string,string>(StringComparer.Ordinal);
        foreach (var entry in zip.Entries.Where(e => e.Name.Length > 0))
        {
            using var stream = entry.Open();
            var name = entry.FullName.Replace('\\', '/');
            if (root == @"C:\RMS" && name.EndsWith(".ps1", StringComparison.Ordinal))
            {
                using var reader = new StreamReader(stream);
                var text = reader.ReadToEnd().Replace(@"D:\RMS", @"C:\RMS");
                files.Add(name, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))));
            }
            else files.Add(name, Convert.ToHexString(SHA256.HashData(stream)));
        }
        return Digest(files);
    }

    public static string InstalledPin(string root) => Digest(Inventory(root));

    internal static SortedDictionary<string,string> Inventory(string root)
    {
        var files = new SortedDictionary<string,string>(StringComparer.Ordinal);
        string Add(string relative)
        {
            var path = root;
            foreach (var part in relative.Split('/'))
            {
                path = Path.Combine(path, part);
                if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException();
            }
            using var file = File.OpenRead(path);
            files.Add(relative, Convert.ToHexString(SHA256.HashData(file)));
            return path;
        }
        if (File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException();
        Add("docker-compose.yml");
        Add("docs/windows-install.md");
        Add("docs/manager.md");
        foreach (var script in new[] { "windows-kit", "install-restaurant", "restaurant-tasks", "environment",
            "backup", "backup-policy", "nightly-backup", "staging-retention", "restore", "deploy",
            "production-release", "update", "rollback", "rollback-policy", "image-policy", "image-retention" })
            Add($"scripts/{script}.ps1");
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(Add("scripts/restaurant-release.json")));
        var migrations = manifest.RootElement.GetProperty("migrations");
        if (migrations.GetArrayLength() == 0) throw new InvalidDataException();
        foreach (var item in migrations.EnumerateArray())
        {
            var id = item.GetString() ?? "";
            if (!Regex.IsMatch(id, @"\A[0-9]{14}_[A-Za-z0-9_]+\z")) throw new InvalidDataException();
            Add($"src/RestaurantManagementSystem.Infrastructure/Migrations/{id}.cs");
        }
        return files;
    }
}
