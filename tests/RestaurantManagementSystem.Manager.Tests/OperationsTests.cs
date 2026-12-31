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
        Assert.Equal("1.0.22",Stage.Next("1.0.21"));
        Assert.Throws<InvalidDataException>(()=>Stage.Next("1.0.21 -Environment Production"));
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
    public void ApprovesOnlyTheEmbeddedStagingCompose()
    {
        using (var source = typeof(OperationsPolicy).Assembly.GetManifestResourceStream("approved/docker-compose.staging.yml")!)
        using (var dest = File.Create(Path.Combine(folder,"docker-compose.staging.yml"))) source.CopyTo(dest);
        Assert.Matches("^[A-F0-9]{64}$",OperationsPolicy.VerifiedHash(folder,"docker-compose.staging.yml"));
        Directory.CreateDirectory(Path.Combine(folder,"scripts"));
        File.WriteAllText(Path.Combine(folder,"scripts","deploy.ps1"),"retired");
        Assert.Throws<InvalidDataException>(()=>OperationsPolicy.VerifiedHash(folder,"scripts/deploy.ps1"));
        File.AppendAllText(Path.Combine(folder,"docker-compose.staging.yml"),"# unexpected\n");
        Assert.Throws<InvalidDataException>(()=>OperationsPolicy.VerifiedHash(folder,"docker-compose.staging.yml"));
    }
}
