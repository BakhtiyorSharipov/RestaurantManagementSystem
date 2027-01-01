using System.Text.Json;
using System.Text.RegularExpressions;

namespace RestaurantManagementSystem.Operations.Core;

// Deployments pull ghcr.io/bakhtiyorsharipov/rms-{api,client}@sha256 and then tag it. Removing only the
// version tag leaves the pulled reference holding the image, so its disk space is never freed.
// Retention drops those references once no plain tag uses the image. Never by ID, force or prune.
public static class PulledImages
{
    private static readonly Regex Pulled =
        new(@"\Aghcr\.io/bakhtiyorsharipov/rms-(?:api|client)@sha256:[a-f0-9]{64}\z", RegexOptions.CultureInvariant);
    private static readonly Regex Id = new(@"\Asha256:[a-f0-9]{64}\z", RegexOptions.CultureInvariant);

    // Pulled references of one image that may be removed. Empty while any plain tag still names it.
    public static string[] Releasable(Func<string[], string> run, string id)
    {
        if (!Id.IsMatch(id)) throw new InvalidDataException();
        var parts = run(["image", "inspect", "--format", "{{json .RepoTags}}|{{json .RepoDigests}}", id]).Split('|');
        if (parts.Length != 2) throw new InvalidDataException();
        var names = parts.SelectMany(part => JsonSerializer.Deserialize<string[]?>(part) ?? []).Distinct().ToArray();
        if (names.Any(name => !name.Contains('@'))) return [];
        return names.Where(name => Pulled.IsMatch(name)).Order(StringComparer.Ordinal).ToArray();
    }

    // Local image IDs that carry an RMS GHCR reference.
    public static string[] Images(Func<string[], string> run) =>
        run(["image", "ls", "--no-trunc", "--format", "{{.Repository}}\t{{.ID}}"])
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Split('\t'))
            .Where(f => f.Length == 2 && f[0] is "ghcr.io/bakhtiyorsharipov/rms-api" or "ghcr.io/bakhtiyorsharipov/rms-client" && Id.IsMatch(f[1]))
            .Select(f => f[1]).Distinct().Order(StringComparer.Ordinal).ToArray();

    // An image downloaded in the last two days may belong to a deployment that will retry on the
    // next poll; deleting it would mean downloading it again. Docker keeps no pull date, so each
    // download is recorded in a small journal (RecordPull). Images not in the journal fall back to
    // their build date. Unreadable dates count as recent, so the image stays.
    public static bool Recent(Func<string[], string> run, string id, DateTimeOffset now, string? journalFolder = null)
    {
        if (journalFolder != null && ReadJournal(journalFolder).TryGetValue(id, out var pulled))
            return now - pulled < TimeSpan.FromDays(2);

        return !DateTimeOffset.TryParse(run(["image", "inspect", "--format", "{{.Created}}", id]),
                System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var created) ||
            now - created < TimeSpan.FromDays(2);
    }

    private const string JournalName = "pulled-images.json";

    public static void RecordPull(string journalFolder, string id, DateTimeOffset now)
    {
        try
        {
            Directory.CreateDirectory(journalFolder);
            var entries = ReadJournal(journalFolder)
                .Where(p => now - p.Value < TimeSpan.FromDays(30))
                .ToDictionary(p => p.Key, p => p.Value);
            entries[id] = now;
            File.WriteAllText(Path.Combine(journalFolder, JournalName),
                System.Text.Json.JsonSerializer.Serialize(entries.ToDictionary(p => p.Key, p => p.Value.ToString("O"))));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The journal only protects downloads; without it the build-date rule still applies.
        }
    }

    private static Dictionary<string, DateTimeOffset> ReadJournal(string journalFolder)
    {
        try
        {
            var path = Path.Combine(journalFolder, JournalName);
            if (!File.Exists(path) || new FileInfo(path).Length > 65536) return [];
            var raw = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? [];
            var result = new Dictionary<string, DateTimeOffset>();
            foreach (var (key, value) in raw)
                if (DateTimeOffset.TryParse(value, System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.RoundtripKind, out var time))
                    result[key] = time;
            return result;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            return [];
        }
    }

    public static int Release(Func<string[], string> run, string id, IReadOnlyCollection<string> expected)
    {
        var current = Releasable(run, id);
        if (!current.SequenceEqual(expected)) throw new InvalidDataException("Image references changed during review.");
        foreach (var reference in current) run(["image", "rm", "--no-prune", reference]);
        return current.Length;
    }
}
