using System.Globalization;
using System.Text.Json;

namespace Rms.Staging;

internal enum TriggerRepair { None, Create, Enable }

internal static class NativeDefinition
{
    internal static string Defaults(Job job) => job switch
    {
        Job.Staging => "Deploy",
        Job.Backup => "02:00-Keep",
        Job.Images => "Both",
        _ => throw new InvalidDataException()
    };

    internal static string Timing(Job job, string mode) => job switch
    {
        Job.Staging => "Every five minutes",
        Job.Backup => $"Daily at {mode[..5]}, checking every 15 minutes",
        Job.Images => "Daily at 03:00, retry up to three times",
        _ => throw new InvalidDataException()
    };

    internal static void Fill(dynamic def, string account, string root, string runner, NativeJob plan, DateTime now)
    {
        if (string.IsNullOrWhiteSpace(account) || NativeJob.Parse(plan.Arguments.Split(' ')) != plan)
            throw new InvalidDataException();
        def.Principal.UserId = account;
        def.Principal.LogonType = 3;
        def.Principal.RunLevel = 0;
        dynamic settings = def.Settings;
        settings.Enabled = false;
        settings.MultipleInstances = 2;
        settings.StartWhenAvailable = plan.Id != Job.Staging;
        settings.DisallowStartIfOnBatteries = false;
        settings.StopIfGoingOnBatteries = false;
        if (plan.Id == Job.Images)
        {
            settings.RestartInterval = "PT15M";
            settings.RestartCount = 3;
        }
        SetTrigger((object)def, plan, now);
        dynamic action = def.Actions.Create(0);
        action.Path = runner;
        action.WorkingDirectory = root;
        action.Arguments = plan.Arguments;
    }

    internal static void SetTrigger(dynamic def, NativeJob plan, DateTime now)
    {
        var staging = plan.Id == Job.Staging;
        var start = staging ? now.AddMinutes(5) : now.Date.Add(plan.Id == Job.Backup
            ? TimeOnly.ParseExact(plan.Options[..5], "HH:mm", CultureInfo.InvariantCulture).ToTimeSpan()
            : TimeSpan.FromHours(3));
        dynamic trigger = def.Triggers.Create(staging ? 1 : 2);
        trigger.StartBoundary = start.ToString("s", CultureInfo.InvariantCulture);
        trigger.Enabled = true;
        if (!staging) trigger.DaysInterval = (short)1;
        if (staging) trigger.Repetition.Interval = "PT5M";
        if (plan.Id == Job.Backup)
        {
            trigger.Repetition.Interval = "PT15M";
            trigger.Repetition.Duration = "P1D";
            trigger.Repetition.StopAtDurationEnd = true;
        }
    }

    internal static TriggerRepair Inspect(dynamic def) => (int)def.Triggers.Count switch
    {
        0 => TriggerRepair.Create,
        1 when !(bool)def.Triggers[1].Enabled => TriggerRepair.Enable,
        _ => TriggerRepair.None
    };

    internal static void Repair(dynamic def, NativeJob plan, TriggerRepair approved, DateTime now)
    {
        if (Inspect((object)def) != approved) throw new InvalidDataException("Trigger changed during review.");
        if (approved == TriggerRepair.Create) SetTrigger((object)def, plan, now);
        if (approved == TriggerRepair.Enable) def.Triggers[1].Enabled = true;
    }
}

internal static class RunHistory
{
    internal static string DirectoryPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RMS", "ScheduleRuns");

    internal static void Record(string directory, Job job, string outcome, DateTimeOffset time)
    {
        Directory.CreateDirectory(directory);
        var file = Path.Combine(directory, job + ".jsonl");
        if (File.GetAttributes(directory).HasFlag(FileAttributes.ReparsePoint) ||
            (File.Exists(file) && (new FileInfo(file).Length > 65536 || File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint))))
            throw new InvalidDataException();
        var lines = File.Exists(file) ? File.ReadLines(file).TakeLast(49).ToArray() : [];
        var entry = JsonSerializer.Serialize(new { time, outcome });
        var temp = file + "." + Guid.NewGuid().ToString("N");
        File.WriteAllLines(temp, lines.Append(entry));
        File.Move(temp, file, true);
    }

    internal static string Read(string directory, Job job)
    {
        var file = Path.Combine(directory, job + ".jsonl");
        if (!File.Exists(file)) return "No native runs recorded on this account.";
        if (new FileInfo(file).Length > 65536 || File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException("Check the local schedule history.");
        return string.Join(Environment.NewLine, File.ReadLines(file).TakeLast(12).Reverse().Select(line =>
        {
            using var json = JsonDocument.Parse(line);
            var data = json.RootElement;
            return $"{data.GetProperty("time").GetDateTimeOffset().LocalDateTime:g}   {data.GetProperty("outcome").GetString()}";
        }));
    }
}
