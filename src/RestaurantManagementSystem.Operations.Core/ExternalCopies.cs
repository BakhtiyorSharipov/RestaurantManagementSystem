using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RestaurantManagementSystem.Operations.Core;

public sealed class ExternalCopies(string storage, Func<string, string> identify)
{
    private sealed record Copy(string id, string hash);
    private sealed record Slot(string site, string volume, string letter, Copy[] copies, bool enabled);
    private static readonly JsonSerializerOptions Options = new() { AllowDuplicateProperties = false, RespectRequiredConstructorParameters = true };

    [SupportedOSPlatform("windows")]
    public static ExternalCopies Windows(string storage) => new(storage, letter =>
    {
        if (!Regex.IsMatch(letter, "^[A-Z]$")) throw new InvalidDataException();
        dynamic locator = Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator", true)!)!;
        dynamic wmi = locator.ConnectServer(".", @"root\Microsoft\Windows\Storage");
        dynamic ByLetter(string type, char drive)
        {
            foreach (dynamic row in wmi.ExecQuery("SELECT * FROM " + type))
                if (row.DriveLetter != null && Convert.ToChar((object)row.DriveLetter) == drive) return row;
            throw new IOException();
        }
        dynamic One(string query)
        {
            var items = new List<object>();
            foreach (var row in wmi.ExecQuery(query)) items.Add(row);
            return items.Single();
        }
        int Disk(char drive) => (int)ByLetter("MSFT_Partition", drive).DiskNumber;
        var number = Disk(letter[0]);
        dynamic disk = One($"SELECT * FROM MSFT_Disk WHERE Number = {number}");
        dynamic volume = ByLetter("MSFT_Volume", letter[0]);
        if ((int)disk.BusType != 7 || (bool)disk.IsBoot || (bool)disk.IsSystem || Disk(storage[0]) == number ||
            (string)volume.FileSystem != "NTFS" || string.IsNullOrWhiteSpace((string)volume.UniqueId))
            throw new InvalidDataException();
        return (string)volume.UniqueId;
    });

    internal Func<string, string, string> Destination { get; init; } = (letter, site) => $@"{letter}:\RMS-{site}";

    public string Execute(string mode, bool offline = false, string letter = "", BackupSnapshot? source = null)
    {
        var logs = Path.Combine(storage + "-Logs", "Production");
        BackupStore.Folder(logs);
        var limit = offline ? 4 : 14;
        string FileFor(bool other) => Path.Combine(logs, other ? "usb-offline.json" : "usb-nightly.json");
        Slot? Read(string path)
        {
            if (!File.Exists(path)) return null;
            BackupStore.Regular(path);
            if (new FileInfo(path).Length > 32768) throw new InvalidDataException();
            var slot = JsonSerializer.Deserialize<Slot>(File.ReadAllText(path), Options) ?? throw new InvalidDataException();
            if (!Regex.IsMatch(slot.letter, @"\A[A-Z]\z") || !Regex.IsMatch(slot.site, @"\A[a-f0-9]{32}\z") ||
                string.IsNullOrWhiteSpace(slot.volume) || slot.copies.Length > 14 ||
                slot.copies.Select(x => x.id).Distinct().Count() != slot.copies.Length ||
                slot.copies.Any(x => !Regex.IsMatch(x.id, @"\A[0-9_-]{23}\z") || !Regex.IsMatch(x.hash, @"\A[A-F0-9]{64}\z")))
                throw new InvalidDataException();
            return slot;
        }
        var file = FileFor(offline);
        var state = Read(file);
        if (mode == "Configure")
        {
            if (!Regex.IsMatch(letter, @"\A[A-Z]\z")) throw new InvalidDataException();
            var volume = identify(letter);
            if (Read(FileFor(!offline)) is { enabled: true } peer && peer.volume == volume) throw new InvalidOperationException();
            state = state?.volume == volume ? state with { letter = letter, enabled = true } :
                new(Guid.NewGuid().ToString("N"), volume, letter, [], true);
        }
        if (state == null || !state.enabled)
        {
            if (mode is "Nightly" or "Status") return state == null ? "Not configured" : "Disabled";
            throw new InvalidDataException();
        }
        if (mode == "Disable")
        {
            BackupStore.Write(file, JsonSerializer.Serialize(state with { enabled = false }), true);
            return "Disabled. Existing copies preserved.";
        }
        void Connected()
        {
            if (identify(state.letter) != state.volume) throw new IOException();
        }
        var target = Destination(state.letter, state.site);
        var summary = $"{target} | Latest copy {state.copies.FirstOrDefault()?.id ?? "none"}";
        try { Connected(); }
        catch when (mode == "Status") { return "Unavailable | " + summary; }
        if (mode == "Configure" && state.copies.Length == 0) Directory.CreateDirectory(target);
        BackupStore.Folder(target);
        if (mode == "Status") return "Connected | " + summary;
        // Verify reports any damaged copy. A new copy skips damaged ones: they leave the history but stay on the drive.
        var tolerant = mode is "Copy" or "Nightly";
        var history = state.copies.Select(x =>
        {
            try
            {
                var item = BackupStore.Verify(Path.Combine(target, x.id));
                return item.Hash == x.hash ? item : throw new InvalidDataException();
            }
            catch (Exception error) when (tolerant && error is IOException or InvalidDataException or JsonException
                or KeyNotFoundException or UnauthorizedAccessException) { return null; }
        }).OfType<BackupSnapshot>().ToArray();
        if (mode == "Configure")
        {
            BackupStore.Write(file, JsonSerializer.Serialize(state), true);
            return "Configured | " + summary;
        }
        if (mode == "Verify") return history.Length == 0 ? "No copies yet." : $"Verified {history.Length} copies | {summary}";
        var local = Path.Combine(storage + "-Backups", "Production");
        if (mode == "Copy") source = BackupStore.List(local, new List<string>()).First();
        if (mode is not ("Copy" or "Nightly") || source == null || Path.GetDirectoryName(source.Folder) != local)
            throw new InvalidDataException();
        Connected();
        var copy = BackupStore.Copy(source, target);
        var updated = history.Where(x => x.Id != copy.Id).Append(copy).OrderByDescending(x => x.Id, StringComparer.Ordinal).ToArray();
        if (!updated.Take(limit).Contains(copy)) throw new InvalidDataException();
        state = state with { copies = updated.Take(limit).Select(x => new Copy(x.Id, x.Hash)).ToArray() };
        Connected();
        BackupStore.Write(file, JsonSerializer.Serialize(state), true);
        foreach (var old in updated.Skip(limit))
        {
            Connected();
            BackupStore.Expire(old);
        }
        return $"Verified {copy.Id} on {target}";
    }
}
