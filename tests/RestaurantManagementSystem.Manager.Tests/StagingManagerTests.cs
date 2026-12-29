using System.Text;
using System.Text.Json;
using Rms.Staging;

public class StagingManagerTests
{
    private sealed class Fake(Job id) : ISchedule
    {
        public Job Id => id;
        public string Identity => Id.ToString();
        public bool CanEnable { get; set; } = true;
        public bool Fail;
        public int Writes;
        private bool enabled = true;
        public bool Enabled
        {
            get => enabled;
            set
            {
                if (Fail) throw new IOException();
                Writes++;
                enabled = value;
            }
        }
    }

    private readonly Dictionary<Job,Fake> jobs = Schedule.All.ToDictionary(j => j.Id,j => new Fake(j.Id));
    private Dictionary<Job,string> Snapshot() => jobs.ToDictionary(p => p.Key,p => p.Value.Identity);

    [Fact]
    public void PauseAndEnableAreIdempotent()
    {
        ScheduleChanges.Apply(Snapshot(),false,id => jobs[id]);
        ScheduleChanges.Apply(Snapshot(),false,id => jobs[id]);
        Assert.All(jobs.Values,j => { Assert.False(j.Enabled); Assert.Equal(1,j.Writes); });
        ScheduleChanges.Apply(Snapshot(),true,id => jobs[id]);
        Assert.All(jobs.Values,j => Assert.True(j.Enabled));
    }

    [Fact]
    public void IndividualControlLeavesOtherTasksAlone()
    {
        ScheduleChanges.Apply(new Dictionary<Job,string>{{Job.Backup,"Backup"}},false,id => jobs[id]);
        Assert.False(jobs[Job.Backup].Enabled);
        Assert.True(jobs[Job.Staging].Enabled);
        Assert.True(jobs[Job.Images].Enabled);
    }

    [Fact]
    public void StaleSnapshotOrMissingTaskBlocksBatchBeforeWrites()
    {
        var snapshot = Snapshot();
        snapshot[Job.Images] = "other";
        Assert.Throws<InvalidOperationException>(() => ScheduleChanges.Apply(snapshot,false,id => jobs[id]));
        Assert.Throws<IOException>(() => ScheduleChanges.Apply(Snapshot(),false,id => id == Job.Images ? throw new IOException() : jobs[id]));
        Assert.All(jobs.Values,j => Assert.Equal(0,j.Writes));
    }

    [Fact]
    public void RollbackPreservesPreviouslyDisabledTasks()
    {
        jobs[Job.Backup].Enabled = false;
        jobs[Job.Images].Fail = true;
        Assert.Throws<IOException>(() => ScheduleChanges.Apply(Snapshot(),false,id => jobs[id]));
        Assert.True(jobs[Job.Staging].Enabled);
        Assert.False(jobs[Job.Backup].Enabled);
        Assert.True(jobs[Job.Images].Enabled);
    }

    [Fact]
    public void ChangedPinsPermitPauseButBlockEnable()
    {
        jobs[Job.Images].CanEnable = false;
        ScheduleChanges.Apply(Snapshot(),false,id => jobs[id]);
        Assert.Throws<InvalidOperationException>(() => ScheduleChanges.Apply(Snapshot(),true,id => jobs[id]));
        Assert.All(jobs.Values,j => Assert.False(j.Enabled));
    }

    [Fact]
    public void LaunchersAreBoundToRepositoryAndExactTemplate()
    {
        var root = Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString());
        var files = new[]{"update-staging","environment","deploy","backup","image-policy","nightly-backup",
            "backup-policy","staging-retention","install-nightly-backup","image-retention","install-image-retention"};
        var hashes = files.Select(f => @"scripts\"+f+".ps1").Append("docker-compose.yml")
            .Append("docker-compose.staging.yml").ToDictionary(f=>f,_=>new string('A',64));

        static string Encode(string code) => Schedule.Prefix + Convert.ToBase64String(Encoding.Unicode.GetBytes(code));
        foreach (var job in Schedule.All)
        {
            var selected = job.Id switch
            {
                Job.Staging => new[]{"update-staging","environment","deploy","backup","image-policy"},
                Job.Backup => new[]{"nightly-backup","backup-policy","backup","environment","staging-retention","install-nightly-backup"},
                _ => new[]{"environment","image-policy","image-retention","install-image-retention"}
            };
            var pins = selected.Select(f=>@"scripts\"+f+".ps1").ToDictionary(f=>f,f=>hashes[f]);
            if (job.Id != Job.Images)
            {
                var compose = job.Id == Job.Backup ? "docker-compose.yml" : "docker-compose.staging.yml";
                pins.Add(compose,hashes[compose]);
            }
            var raw = JsonSerializer.Serialize(new {root,hashes=pins,environment="Both",retention=true});
            var code = job.Template().Replace("__SETTINGS__",raw).Replace("__CONFIG__",raw)
                .Replace("__AT__","02:00").Replace("__SCOPE__","Both");
            Assert.Contains("Review required",job.Check(root,Encode(code),out var options));
            Assert.Equal(job.Id switch { Job.Backup => "02:00-Rotate", Job.Images => "Both", _ => "Deploy" }, options);
            Assert.Throws<InvalidDataException>(()=>job.Check(root+"2",Encode(code)));
            Assert.Throws<InvalidDataException>(()=>job.Check(root,Encode(code+"\nextra")));
            Assert.Throws<InvalidDataException>(()=>job.Check(root,Encode(code.Replace(raw,raw.Replace("Both","a'b")))));
        }
    }
}
