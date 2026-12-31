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
    // Distinct from the developer Staging Manager tasks, so both can run on one PC.
    public string Name => Backup ? "RMS-Restaurant-Backup" : "RMS-Restaurant-Image-Retention";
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

    public const string FormatFile = "scripts/kit-format.txt";
    private static readonly string[] LegacyScripts = ["windows-kit", "install-restaurant", "restaurant-tasks", "environment",
            "backup", "backup-policy", "nightly-backup", "staging-retention", "restore", "deploy",
            "production-release", "update", "rollback", "rollback-policy", "image-policy", "image-retention"];

    // Match Get-KitFiles. Include paths as well as content so swapping scripts invalidates the pin.
    private static string Digest(SortedDictionary<string,string> files)
    {
        var text = string.Join("\n", files.Select(pair => $"{pair.Value}  {pair.Key}"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    public static void ValidateNativeKit(byte[] bytes)
    {
        using var zip = new ZipArchive(new MemoryStream(bytes, writable: false));
        var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);
        foreach (var entry in zip.Entries)
            if (!entries.TryAdd(entry.FullName.Replace('\\', '/'), entry))
                throw new InvalidDataException("Duplicate kit entry.");
        if (!entries.TryGetValue(FormatFile, out var marker) || marker.Length != 9 ||
            !entries.TryGetValue("scripts/restaurant-release.json", out var manifest))
            throw new InvalidDataException("Incomplete native kit.");
        using var input = marker.Open();
        Span<byte> value = stackalloc byte[9];
        input.ReadExactly(value);
        if (!value.SequenceEqual("native-v2"u8)) throw new InvalidDataException("Unsupported kit.");
        using var stream = manifest.Open();
        using var doc = JsonDocument.Parse(stream);
        var expected = new HashSet<string>(StringComparer.Ordinal)
        {
            FormatFile, "docker-compose.yml", "docs/windows-install.md", "docs/manager.md", "scripts/restaurant-release.json"
        };
        foreach (var item in doc.RootElement.GetProperty("migrations").EnumerateArray())
        {
            var id = item.GetString() ?? "";
            if (!Regex.IsMatch(id, @"\A[0-9]{14}_[A-Za-z0-9_]+\z") ||
                !expected.Add($"src/RestaurantManagementSystem.Infrastructure/Migrations/{id}.cs"))
                throw new InvalidDataException("Invalid migration.");
        }
        if (expected.Count == 5 || !expected.SetEquals(entries.Keys))
            throw new InvalidDataException("Unexpected kit contents.");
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
        var marker = Path.Combine(root, FormatFile);
        if (File.Exists(marker))
        {
            if (!File.ReadAllBytes(Add(FormatFile)).AsSpan().SequenceEqual("native-v2"u8))
                throw new InvalidDataException("Unknown restaurant kit format.");
        }
        else foreach (var script in LegacyScripts) Add($"scripts/{script}.ps1");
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
