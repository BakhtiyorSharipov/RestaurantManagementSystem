using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RestaurantManagementSystem.Manager.Core;

public static class BackupLauncher
{
    public const string Prefix = "-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -EncodedCommand ";

    // Restaurant kits 1.0.20-1.0.26 registered PowerShell tasks. Recognise only that exact launcher, frozen
    // from the retired restaurant-tasks.ps1, so Setup can replace them with Agent tasks. Parse task text as data only.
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
            config.TryGetProperty("retention", out _) ||
            !Regex.IsMatch(config.GetProperty("hashes").GetProperty(@"scripts\nightly-backup.ps1").GetString() ?? "",
                @"\A[a-fA-F0-9]{64}\z")) throw new InvalidDataException();
        var template = Template();
        if (root.Equals(@"C:\RMS", StringComparison.OrdinalIgnoreCase)) template = template.Replace(@"D:\RMS", @"C:\RMS");
        if (images) template = "# RMS-Retention-v2 Production\n" + template;
        template = template.Replace("__JOB__", images ? "images" : "backup").Replace("__KIT__", raw);
        if (template != code) throw new InvalidDataException();
    }

    public static string Template()
    {
        using var source = typeof(BackupLauncher).Assembly.GetManifestResourceStream("restaurant.template")!;
        using var reader = new StreamReader(source);
        return reader.ReadToEnd().ReplaceLineEndings("\n").TrimEnd('\n');
    }
}