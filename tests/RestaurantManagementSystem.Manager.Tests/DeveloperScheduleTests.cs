using Rms.Staging;

namespace RestaurantManagementSystem.Manager.Tests;

public class DeveloperScheduleTests
{
    // Setup refuses to replace existing tasks, so a developer PC must be able to host a restaurant install.
    [Fact]
    public void DeveloperAndRestaurantTasksNeverShareNames()
    {
        var restaurant = Enum.GetValues<RestaurantManagementSystem.Operations.Core.ScheduledJob>()
            .Select(job => new RestaurantManagementSystem.Operations.Core.RestaurantSchedule(job).Name);
        Assert.Empty(Schedule.All.Select(s => s.Name).Intersect(restaurant, StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void AllDefinitionsStartPausedAndUseOnlyTheReviewedRunner()
    {
        if (!OperatingSystem.IsWindows()) return;
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true)!)!;
        service.Connect();
        using var user = System.Security.Principal.WindowsIdentity.GetCurrent();
        foreach (var job in Enum.GetValues<Job>())
        {
            dynamic def = service.NewTask(0);
            var plan = new NativeJob(job, NativeDefinition.Defaults(job), new string('A', job == Job.Backup ? 128 : 64));
            const string runner = @"D:\Tools\RMS-Staging-Manager.exe";
            NativeDefinition.Fill((object)def, user.Name, @"D:\Repo", runner, plan, DateTime.Today);
            Assert.False((bool)def.Settings.Enabled);
            Assert.Equal(0, (int)def.Principal.RunLevel);
            Assert.Equal(3, (int)def.Principal.LogonType);
            Assert.Equal(1, (int)def.Actions.Count);
            Assert.Equal(runner, (string)def.Actions[1].Path);
            Assert.Equal(plan.Arguments, (string)def.Actions[1].Arguments);
            Assert.Contains(plan.Arguments, (string)def.XmlText);
            Assert.Equal(TriggerRepair.None, NativeDefinition.Inspect((object)def));
            string start = def.Triggers[1].StartBoundary;
            def.Triggers[1].Enabled = false;
            Assert.Equal(TriggerRepair.Enable, NativeDefinition.Inspect((object)def));
            NativeDefinition.Repair((object)def, plan, TriggerRepair.Enable, DateTime.Today.AddDays(1));
            Assert.Equal(start, (string)def.Triggers[1].StartBoundary);
            def.Triggers.Clear();
            Assert.Equal(TriggerRepair.Create, NativeDefinition.Inspect((object)def));
            NativeDefinition.Repair((object)def, plan, TriggerRepair.Create, DateTime.Today);
            Assert.Equal(TriggerRepair.None, NativeDefinition.Inspect((object)def));
            Assert.False((bool)def.Settings.Enabled);
        }
    }

    [Fact]
    public void HistoryIsBoundedAndSeparatePerJob()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            for (var i = 0; i < 52; i++)
                RunHistory.Record(folder.FullName, Job.Backup, $"check {i}", DateTimeOffset.Now);
            var lines = RunHistory.Read(folder.FullName, Job.Backup).Split(Environment.NewLine);
            Assert.Equal(12, lines.Length);
            Assert.EndsWith("check 51", lines[0]);
            Assert.EndsWith("check 40", lines[^1]);
            Assert.StartsWith("No native", RunHistory.Read(folder.FullName, Job.Images));
            var file = Assert.Single(folder.GetFiles());
            Assert.Equal(50, File.ReadAllLines(file.FullName).Length);
            File.WriteAllText(file.FullName, new string('x', 65537));
            Assert.Throws<InvalidDataException>(() => RunHistory.Read(folder.FullName, Job.Backup));
        }
        finally { folder.Delete(true); }
    }
}
