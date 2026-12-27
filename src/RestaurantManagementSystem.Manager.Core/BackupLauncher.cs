using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RestaurantManagementSystem.Manager.Core;

public static class BackupLauncher
{
    public const string Prefix = "-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -EncodedCommand ";

    // Parse task text as data only. Match both installer and developer launchers in full.
    public static void Validate(string root, string arguments, bool images = false)
    {
        if (!arguments.StartsWith(Prefix, StringComparison.Ordinal)) throw new InvalidDataException();
        var code = Encoding.Unicode.GetString(Convert.FromBase64String(arguments[Prefix.Length..])).ReplaceLineEndings("\n");
        var match = Regex.Match(code, @"(?m)^\$config = '(.+)' \| ConvertFrom-Json$");
        var raw = match.Groups[1].Value;
        if (!match.Success || raw.Replace("''", "").Contains('\'') || raw.IndexOfAny(['‘','’','‚','‛']) >= 0)
            throw new InvalidDataException();
        using var json = JsonDocument.Parse(raw.Replace("''", "'"), new JsonDocumentOptions { AllowDuplicateProperties = false });
        var config = json.RootElement;
        if (!root.Equals(config.GetProperty("root").GetString(), StringComparison.OrdinalIgnoreCase) ||
            !Regex.IsMatch(config.GetProperty("hashes").GetProperty(@"scripts\nightly-backup.ps1").GetString() ?? "",
                @"\A[a-fA-F0-9]{64}\z")) throw new InvalidDataException();
        var checkout = config.TryGetProperty("retention", out var retention);
        using var source = typeof(BackupLauncher).Assembly.GetManifestResourceStream(checkout ? "checkout.template" : "restaurant.template")!;
        using var reader = new StreamReader(source);
        var template = reader.ReadToEnd().ReplaceLineEndings("\n").Split("$launcher = @'\n")[1].Split("\n'@")[0];
        if (checkout && images) throw new InvalidDataException();
        if (checkout)
        {
            _ = retention.GetBoolean();
            var time = Regex.Match(code, @"-ScheduledAt '([01]\d:[0-5]\d|2[0-3]:[0-5]\d)'$");
            if (!time.Success) throw new InvalidDataException();
            template = template.Replace("__AT__", time.Groups[1].Value).Replace("__CONFIG__", raw);
        }
        else
        {
            if (root.Equals(@"C:\RMS", StringComparison.OrdinalIgnoreCase)) template = template.Replace(@"D:\RMS", @"C:\RMS");
            if (images) template = "# RMS-Retention-v2 Production\n" + template;
            template = template.Replace("__JOB__", images ? "images" : "backup").Replace("__KIT__", raw);
        }
        if (template != code) throw new InvalidDataException();
    }
}