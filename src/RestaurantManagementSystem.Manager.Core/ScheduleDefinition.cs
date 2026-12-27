using RestaurantManagementSystem.Operations.Core;

namespace RestaurantManagementSystem.Manager.Core;

// Populate an unregistered ITaskDefinition. The caller owns create-only registration.
public static class ScheduleDefinition
{
    public static void Fill(dynamic definition, RestaurantSchedule job, string directory, string pin, string account, DateTime today)
    {
        if (directory is not (@"C:\RMS" or @"D:\RMS") || string.IsNullOrWhiteSpace(account))
            throw new InvalidDataException();
        definition.Principal.UserId = account;
        definition.Principal.LogonType = 3; // Interactive token
        definition.Principal.RunLevel = 0;
        dynamic settings = definition.Settings;
        settings.MultipleInstances = 2; // IgnoreNew
        settings.StartWhenAvailable = true;
        settings.DisallowStartIfOnBatteries = false;
        settings.StopIfGoingOnBatteries = false;
        dynamic trigger = definition.Triggers.Create(2); // Daily
        trigger.DaysInterval = (short)1;
        trigger.StartBoundary = today.Date.AddHours(job.Hour).ToString("s", System.Globalization.CultureInfo.InvariantCulture);
        if (job.Backup)
        {
            trigger.Repetition.Interval = "PT15M";
            trigger.Repetition.Duration = "P1D";
        }
        else
        {
            settings.RestartInterval = "PT15M";
            settings.RestartCount = 3;
        }
        dynamic action = definition.Actions.Create(0);
        action.Path = directory + @"\Manager\RMS-Agent.exe";
        action.WorkingDirectory = directory;
        action.Arguments = job.Arguments(pin);
    }
}
