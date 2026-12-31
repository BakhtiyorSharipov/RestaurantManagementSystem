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

}
