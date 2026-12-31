using System.Dynamic;
using System.IO.Compression;
using RestaurantManagementSystem.Manager.Core;
using RestaurantManagementSystem.Operations.Core;

namespace RestaurantManagementSystem.Operations.Tests;

public class RestaurantScheduleTests
{
    private static readonly string Pin = new('B', 64);

    [Theory]
    [InlineData(ScheduledJob.Backup, "RMS-Restaurant-Backup", "--nightly", "02", @"C:\RMS")]
    [InlineData(ScheduledJob.Images, "RMS-Restaurant-Image-Retention", "--retention", "03", @"D:\RMS")]
    public void CreatesLimitedInteractiveDefinitions(ScheduledJob kind, string name, string verb, string hour, string root)
    {
        var job = new RestaurantSchedule(kind);
        dynamic definition = new ExpandoObject();
        definition.Principal = new ExpandoObject();
        definition.Settings = new ExpandoObject();
        definition.Actions = new ExpandoObject();
        definition.Triggers = new ExpandoObject();
        dynamic trigger = new ExpandoObject();
        trigger.Repetition = new ExpandoObject();
        dynamic action = new ExpandoObject();
        definition.Actions.Create = new Func<int,object>(type => type == 0 ? action : throw new InvalidDataException());
        definition.Triggers.Create = new Func<int,object>(type => type == 2 ? trigger : throw new InvalidDataException());
        ScheduleDefinition.Fill(definition, job, root, Pin, "user", new DateTime(2026,1,1));
        Assert.Equal(name, job.Name);
        Assert.Equal(root + @"\Manager\RMS-Agent.exe", (string)action.Path);
        Assert.Equal(root, (string)action.WorkingDirectory);
        Assert.Equal($"{verb} {Pin}", (string)action.Arguments);
        Assert.Equal(job, RestaurantSchedule.Parse(((string)action.Arguments).Split(' ')));
        Assert.Equal("user", (string)definition.Principal.UserId);
        Assert.Equal(3, (int)definition.Principal.LogonType);
        Assert.Equal(0, (int)definition.Principal.RunLevel);
        Assert.Equal(2, (int)definition.Settings.MultipleInstances);
        Assert.True((bool)definition.Settings.StartWhenAvailable);
        Assert.False((bool)definition.Settings.DisallowStartIfOnBatteries);
        Assert.False((bool)definition.Settings.StopIfGoingOnBatteries);
        Assert.Equal($"2026-01-01T{hour}:00:00", (string)trigger.StartBoundary);
        if (job.Backup)
        {
            Assert.Equal("P1D", (string)trigger.Repetition.Duration);
            Assert.Equal("PT15M", (string)trigger.Repetition.Interval);
        }
        else
        {
            Assert.Equal(3, (int)definition.Settings.RestartCount);
            Assert.Equal("PT15M", (string)definition.Settings.RestartInterval);
        }
    }

    [Fact]
    public void WindowsCanSerializeUnregisteredDefinitions()
    {
        if (!OperatingSystem.IsWindows()) return;
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true)!)!;
        service.Connect();
        using var user = System.Security.Principal.WindowsIdentity.GetCurrent();
        foreach (var kind in Enum.GetValues<ScheduledJob>())
        {
            dynamic definition = service.NewTask(0);
            var job = new RestaurantSchedule(kind);
            ScheduleDefinition.Fill(definition, job, @"D:\RMS", Pin, user.Name, DateTime.Today);
            var xml = (string)definition.XmlText;
            Assert.Contains(job.Arguments(Pin), xml);
            Assert.Contains("InteractiveToken", xml);
            Assert.Contains("IgnoreNew", xml);
        }
    }

    [Fact]
    public void RejectsArbitraryCommandsAndRoots()
    {
        Assert.Throws<InvalidDataException>(() => RestaurantSchedule.Parse(["--startup", Pin]));
        Assert.Throws<InvalidDataException>(() => RestaurantSchedule.Parse(["--nightly", Pin, "extra"]));
        var job = new RestaurantSchedule(ScheduledJob.Backup);
        Assert.Throws<InvalidDataException>(() => job.Arguments(Pin + "\n"));
        Assert.Throws<InvalidDataException>(() => ScheduleDefinition.Fill(new ExpandoObject(), job, @"E:\RMS", Pin, "user", DateTime.Today));
    }

    [Theory]
    [InlineData(@"C:\RMS", false)]
    [InlineData(@"D:\RMS", false)]
    [InlineData(@"C:\RMS", true)]
    [InlineData(@"D:\RMS", true)]
    public void PinCoversInstalledKitAndDriveSubstitution(string root, bool native)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            void Write(string relative, string value)
            {
                var file = Path.Combine(folder.FullName, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, value);
            }
            Write("scripts/restaurant-release.json", """{"migrations":["20260101000000_Test"]}""");
            Write("src/RestaurantManagementSystem.Infrastructure/Migrations/20260101000000_Test.cs", "migration");
            Write("docs/manager.md", "Manager");
            Write("docs/windows-install.md", "Setup");
            Write("docker-compose.yml", "compose");
            if (native) Write(RestaurantSchedule.FormatFile, "native-v2");
            else foreach (var name in "windows-kit install-restaurant restaurant-tasks environment backup backup-policy nightly-backup staging-retention restore deploy production-release update rollback rollback-policy image-policy image-retention".Split(' '))
                Write($"scripts/{name}.ps1", @"D:\RMS");
            using var zip = new MemoryStream();
            ZipFile.CreateFromDirectory(folder.FullName, zip);
            if (native) RestaurantSchedule.ValidateNativeKit(zip.ToArray());
            var pin = RestaurantSchedule.PackagePin(zip.ToArray(), root);
            foreach (var file in folder.GetFiles("*.ps1", SearchOption.AllDirectories))
                File.WriteAllText(file.FullName, root);
            Assert.Equal(pin, RestaurantSchedule.InstalledPin(folder.FullName));
            Write("scripts/backup-policy.ps1", "changed");
            if (native)
            {
                using var extra = new MemoryStream();
                ZipFile.CreateFromDirectory(folder.FullName, extra);
                Assert.Throws<InvalidDataException>(() => RestaurantSchedule.ValidateNativeKit(extra.ToArray()));
                Write("docs/manager.md", "changed");
            }
            Assert.NotEqual(pin, RestaurantSchedule.InstalledPin(folder.FullName));
            Write("scripts/restaurant-release.json", """{"migrations":["../outside"]}""");
            Assert.Throws<InvalidDataException>(() => RestaurantSchedule.InstalledPin(folder.FullName));
        }
        finally { folder.Delete(true); }
    }
}
