using System.Text;
using System.Text.Json;
using Rms.Staging;

public class OperationsTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("rms-operations-").FullName;
    private static readonly string Sha = new('a',40);
    public void Dispose() => Directory.Delete(folder,true);

    [Theory]
    [InlineData("completed","success",true)]
    [InlineData("in_progress","success",false)]
    [InlineData("completed","failure",false)]
    [InlineData("queued",null,false)]
    public void CiRequiresCurrentSuccessfulPush(string status,string? conclusion,bool ready)
    {
        var head = JsonSerializer.Serialize(new {sha=Sha});
        var runs = JsonSerializer.Serialize(new {workflow_runs=new[]{new {
            head_sha=Sha, head_branch="master", @event="push",head_repository=new {full_name=BuildInfo.Repo},
            id=42,status,conclusion
        }}});
        Assert.Equal(ready,BuildInfo.Parse(head,runs).Ready);
        Assert.False(BuildInfo.Parse(head,runs.Replace(Sha,new string('b',40))).Ready);
        Assert.Throws<InvalidDataException>(()=>BuildInfo.Parse(head,runs.Replace("master","production")));
        Assert.Throws<InvalidDataException>(()=>BuildInfo.Parse(head,runs.Replace(BuildInfo.Repo,"other")));
    }

    [Fact]
    public void FixedCommandsCannotSelectProduction()
    {
        Assert.Equal(new[]{"update-staging.ps1"},OperationsPolicy.Arguments(null,false));
        Assert.Equal(new[]{"update-staging.ps1","-Apply"},OperationsPolicy.Arguments(null,true));
        Assert.Equal(new[]{"rollback.ps1","-Environment","Staging","-Version","1.0.21","-Apply"},
            OperationsPolicy.Arguments("1.0.21",true));
        Assert.Throws<InvalidDataException>(()=>OperationsPolicy.Arguments("1.0.21 -Environment Production",true));
    }

    [Fact]
    public void ReceiptAndMigrationChecks()
    {
        var file = Path.Combine(folder,"release-1.0.22.json");
        void Save(string after) => File.WriteAllText(file,JsonSerializer.Serialize(new {
            version="1.0.22",previous="1.0.21",environment="Staging",commit=Sha,
            migrationsBefore="initial",migrationsAfter=after,previousImages=new {api="image"}
        }));
        Save("changed");
        Assert.Null(Records.Read("1.0.22",folder).Previous);
        Save("initial");
        var ready = Records.Read("1.0.22",folder);
        Assert.Equal("1.0.21",ready.Previous);
        Assert.Equal(Sha,ready.Commit);
        File.WriteAllText(Path.Combine(folder,"pending.json"),"{}");
        Assert.Null(Records.Read("1.0.22",folder).Previous);
        File.WriteAllText(file,"invalid");
        Assert.Contains("Review",Records.Read("1.0.22",folder).History);
    }

    [Fact]
    public void TranscriptHidesSensitiveOutput()
    {
        File.WriteAllLines(Path.Combine(folder,"2026-12-20.log"),[
            "Host Application: powershell -EncodedCommand ABC","password=abcd","[api] Elapsed token=123",
            "[1/5] Creating mandatory backup","PS>TerminatingError: private text"]);
        var events = Records.Read("1.0.22",folder).Events;
        Assert.Contains("mandatory backup",events);
        Assert.Contains("PowerShell error",events);
        foreach (var secret in new[]{"ABC","abcd","private","123"}) Assert.DoesNotContain(secret,events);
    }

    [Fact]
    public void HashRefreshRequiresMatchingReviewedFilesAndPreservesLauncher()
    {
        var job = Schedule.All.Single(j => j.Id == Job.Staging);
        Directory.CreateDirectory(Path.Combine(folder,"scripts"));
        var hashes = new Dictionary<string,string>();
        foreach (var file in new[]{"scripts/update-staging.ps1","scripts/deploy.ps1","scripts/environment.ps1",
            "scripts/backup.ps1","scripts/image-policy.ps1","docker-compose.staging.yml"})
        {
            using var source = typeof(OperationsPolicy).Assembly.GetManifestResourceStream("approved/"+file)!;
            using (var dest = File.Create(Path.Combine(folder,file))) source.CopyTo(dest);
            hashes[file.Replace('/','\\')] = OperationsPolicy.VerifiedHash(folder,file);
        }
        var original = hashes[@"scripts\deploy.ps1"];
        hashes[@"scripts\deploy.ps1"] = new string('0',64);
        var body = job.Template().Replace("__SETTINGS__",JsonSerializer.Serialize(new {root=folder,hashes}));
        var args = Schedule.Prefix + Convert.ToBase64String(Encoding.Unicode.GetBytes(body));
        var plan = OperationsPolicy.RefreshPlan(job,folder,args);
        Assert.Single(plan.Files);
        Assert.Equal(body.Replace(new string('0',64),original),
            Encoding.Unicode.GetString(Convert.FromBase64String(plan.Arguments[Schedule.Prefix.Length..])));
        File.AppendAllText(Path.Combine(folder,"scripts","deploy.ps1"),"unexpected");
        Assert.Throws<InvalidDataException>(()=>OperationsPolicy.RefreshPlan(job,folder,args));
    }
}
