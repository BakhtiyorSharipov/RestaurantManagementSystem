using System.Globalization;

namespace RestaurantManagementSystem.Operations.Core;

// One small, bounded history. Persist only time and known codes, never process output.
public static class AgentJournal
{
    private static string Location(string root)
    {
        var folder = Path.Combine(root + "-Logs", "Production");
        var path = Path.Combine(folder, "agent.log");
        foreach (var part in new[] { root + "-Logs", folder, path })
        {
            try
            {
                if (File.GetAttributes(part).HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException();
            }
            catch (FileNotFoundException) when (part == path) { }
        }
        return path;
    }

    public static void Write(string root, AgentEvent update)
    {
        var file = Location(root);
        using var output = new FileStream(file, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read);
        if (output.Length >= 1024 * 1024) output.SetLength(0);
        output.Seek(0, SeekOrigin.End);
        var entry = FormattableString.Invariant($"{DateTime.UtcNow:O}|{update.State}|{update.Error}\n");
        output.Write(System.Text.Encoding.UTF8.GetBytes(entry));
    }

    public static IEnumerable<string> Recent(string root)
    {
        var file = Location(root);
        if (!File.Exists(file)) yield break;
        using var input = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        input.Position = Math.Max(0, input.Length - 16384);
        using var reader = new StreamReader(input);
        foreach (var line in reader.ReadToEnd().Split('\n').Reverse().Take(21))
        {
            var parts = line.Split('|');
            if (parts.Length != 3 || !DateTime.TryParseExact(parts[0], "O", CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out var time) || !Enum.TryParse<AgentState>(parts[1], out var state)
                || !Enum.IsDefined(state)) continue;
            var detail = Enum.TryParse<Failure>(parts[2], out var failure) && Enum.IsDefined(failure) ? $" ({failure})" : "";
            yield return $"{time.ToLocalTime():g}   Agent   {state}{detail}";
        }
    }
}
