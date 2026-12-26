using Rms.Staging;

public class MaintenanceTests
{
    private const string Id = "2026-12-26_17-15-19-067";

    [Fact]
    public void OnlyFixedMaintenanceActionsAndValidBackups()
    {
        foreach (var action in Enum.GetValues<Care>())
        {
            var preview = MaintenancePolicy.Command(action,action == Care.Verify ? Id : null,null);
            Assert.Equal("staging-maintenance.ps1",preview[0]);
            Assert.DoesNotContain("-Approval",preview);
            Assert.DoesNotContain("Production",preview);
        }
        Assert.Throws<InvalidDataException>(()=>MaintenancePolicy.Command((Care)999,null,null));
        Assert.Throws<InvalidDataException>(()=>MaintenancePolicy.Command(Care.Verify,"../"+Id,null));
        Assert.Throws<InvalidDataException>(()=>MaintenancePolicy.Command(Care.Verify,Id,"-Apply"));
        Assert.Throws<InvalidDataException>(()=>MaintenancePolicy.Command(Care.Images,Id,null));
        Assert.Throws<InvalidDataException>(()=>MaintenancePolicy.Command(Care.Inspect,null,new string('A',64)));
        Assert.False(MaintenancePolicy.BackupId("2026-02-31_17-15-19-067"));
    }

    [Fact]
    public void BackupListRequiresThreeNonEmptyFiles()
    {
        var folder = Directory.CreateTempSubdirectory("rms-copies-");
        try
        {
            var copy = folder.CreateSubdirectory(Id);
            folder.CreateSubdirectory("other");
            foreach(var name in new[]{"database.dump","uploads.tar.gz"})
                File.WriteAllText(Path.Combine(copy.FullName,name),"ok");
            var info = Path.Combine(copy.FullName,"images.txt");
            File.WriteAllText(info,"");
            Assert.False(Assert.Single(MaintenancePolicy.List(folder.FullName)).Complete);
            File.WriteAllText(info,"ok");
            var valid = Assert.Single(MaintenancePolicy.List(folder.FullName));
            Assert.True(valid.Complete);
            Assert.Equal(6,valid.Size);
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void ActivitySeparatesChecksAndFiltersRawOutput()
    {
        var runs = DeploymentRun.Parse([
            "Start time: 20261226100000","[1/5] Creating mandatory backup",
            "[5/5] Recording verified release","Staging deployment verified: 1.0.23",
            "End time: 20261226100104",
            "Время начала: 20261226110000","Host Application: -EncodedCommand secret",
            "PS>TerminatingError: private","Время окончания: 20261226110002",
            "Start time: 20261226120000","[api] Elapsed 10 seconds"
        ],new DateTime(2026,12,26,12,0,12),true);
        Assert.Equal(3,runs.Length);
        Assert.Equal("Running",runs[0].Outcome);
        Assert.Equal("Failed",runs[1].Outcome);
        Assert.DoesNotContain("private",runs[1].Detail);
        Assert.DoesNotContain("secret",runs[1].Detail);
        Assert.Equal("Deployed",runs[2].Outcome);
        Assert.Equal("5/5",runs[2].Steps);
        Assert.Equal("1m 04s",runs[2].Duration);
    }
}
