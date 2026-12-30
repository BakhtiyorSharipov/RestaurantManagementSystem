using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace Rms.Staging;

public sealed class ManagerUpdateTests : IDisposable
{
    private readonly DirectoryInfo temp = Directory.CreateTempSubdirectory("rms-update-");
    private readonly BuildInfo build = new(new string('a', 40), "success", 23);
    private string FileAt(string name) => Path.Combine(temp.FullName, name);
    public void Dispose()
    {
        foreach (var f in temp.EnumerateFiles("*", SearchOption.AllDirectories))
            f.Attributes &= ~FileAttributes.ReadOnly;
        temp.Delete(true);
    }

    [Fact]
    public void RepinningChangesOnlyTheExecutableDigestInRealWindowsDefinitions()
    {
        if (!OperatingSystem.IsWindows()) return;
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true)!)!;
        service.Connect();
        using var user = System.Security.Principal.WindowsIdentity.GetCurrent();
        var runner = FileAt("RMS-Staging-Manager.exe");
        var candidate = FileAt("candidate.exe");
        File.WriteAllText(runner, "old");
        File.WriteAllText(candidate, "next");
        File.WriteAllText(FileAt("docker-compose.yml"), "private");
        File.WriteAllText(FileAt("docker-compose.staging.yml"), "staging");
        foreach (var job in Enum.GetValues<Job>())
        {
            var options = job == Job.Backup ? "04:30-Rotate" : NativeDefinition.Defaults(job);
            var old = new NativeJob(job, options, NativeJob.Digest(temp.FullName, runner, job, options));
            var next = ScheduleUpgrade.Repin(temp.FullName, runner, old, candidate);
            Assert.NotEqual(old.Pin, next.Pin);
            if (job == Job.Backup) Assert.Equal(old.Pin[..64], next.Pin[..64]);
            dynamic definition = service.NewTask(0);
            NativeDefinition.Fill((object)definition, user.Name, temp.FullName, runner, old, DateTime.Today);
            foreach (var enabled in new[] { true, false })
            {
                definition.Settings.Enabled = enabled;
                string xml = definition.XmlText;
                var result = ScheduleUpgrade.Rewrite((object)service.NewTask(0), xml, next);
                Assert.Equal(xml.Replace(old.Pin, next.Pin), result);
                definition.XmlText = result;
                Assert.Equal(result, (string)definition.XmlText);
                definition.XmlText = xml;
            }
        }
    }

    [Fact]
    public void BackupChangesAreNeverSilentlyApproved()
    {
        File.WriteAllText(FileAt("runner"), "old");
        File.WriteAllText(FileAt("next"), "new");
        File.WriteAllText(FileAt("docker-compose.yml"), "original");
        const string mode = "02:00-Keep";
        var previous = new NativeJob(Job.Backup, mode, NativeJob.Digest(temp.FullName, FileAt("runner"), Job.Backup, mode));
        File.WriteAllText(FileAt("docker-compose.yml"), "changed");
        Assert.Throws<InvalidDataException>(() => ScheduleUpgrade.Repin(temp.FullName, FileAt("runner"), previous, FileAt("next")));
    }

    private string Git(params string[] args)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = temp.FullName, RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var process = Process.Start(start)!;
        var text = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
        return text.Trim();
    }

    [Fact]
    public void CheckoutFollowsOnlyPassingMasterAndPreservesLocalEdits()
    {
        Git("init", "-b", "master", "origin");
        Directory.CreateDirectory(FileAt("origin/scripts"));
        File.WriteAllText(FileAt("origin/scripts/test"), "one");
        using (var stream = typeof(Stage).Assembly.GetManifestResourceStream("approved/docker-compose.staging.yml")!)
        using (var file = File.Create(FileAt("origin/docker-compose.staging.yml"))) stream.CopyTo(file);
        BuildInfo Commit()
        {
            Git("-C", "origin", "add", ".");
            Git("-C", "origin", "-c", "user.name=Test", "-c", "user.email=test@example.invalid", "-c", "commit.gpgsign=false", "commit", "-m", "fixture");
            return build with { Sha = Git("-C", "origin", "rev-parse", "HEAD") };
        }
        var path = FileAt("checkout");
        string Sync(BuildInfo b) => DeploymentCheckout.Sync("git", path, FileAt("origin").Replace('\\','/'), b);
        var first = Commit();
        Assert.Throws<InvalidDataException>(() => Sync(first with { Status = "pending" }));
        Assert.Equal(path, Sync(first));
        Assert.False(File.Exists(path + ".lock"));
        using (DeploymentCheckout.Lease(path + ".lock"))
            Assert.Throws<IOException>(() => Sync(first)); // A concurrent deployment holds the lock.
        Assert.False(File.Exists(path + ".lock"));
        File.WriteAllText(FileAt("origin/scripts/test"), "two");
        var second = Commit();
        Assert.Throws<InvalidDataException>(() => Sync(build));
        Sync(second);
        Assert.Equal(second.Sha, Git("-C", path, "rev-parse", "HEAD"));
        var scratch = Path.Combine(path, "user.txt");
        File.WriteAllText(scratch, "keep");
        Assert.Throws<InvalidDataException>(() => Sync(second));
        Assert.Equal("keep", File.ReadAllText(scratch));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RestoresExecutableAndTaskStateOnFailure(bool duringRefresh)
    {
        var file = FileAt("runner");
        var update = FileAt("candidate");
        File.WriteAllText(file, "previous");
        File.WriteAllText(update, "new");
        int pins = 0;
        Assert.Throws<IOException>(() => ManagerSwap.Apply(file, update, FileAt("previous"),
            () => { pins++; if (duringRefresh) throw new IOException(); },
            () => throw new IOException(), () => pins--));
        Assert.Equal(0, pins);
        Assert.Equal("previous", File.ReadAllText(file));
    }

    [Fact]
    public void SuccessKeepsRollbackCopy()
    {
        File.WriteAllText(FileAt("runner"), "old");
        File.WriteAllText(FileAt("next"), "new");
        ManagerSwap.Apply(FileAt("runner"), FileAt("next"), FileAt("saved"), () => { },
            () => Assert.Equal("new", File.ReadAllText(FileAt("runner"))), () => Assert.Fail());
        Assert.Equal("old", File.ReadAllText(FileAt("saved")));
    }

    [Fact]
    public void ArtifactMustBelongToExactMasterRunAndHaveOnlyOneVerifiedFile()
    {
        using var data = new MemoryStream();
        using (var zip = new ZipArchive(data, ZipArchiveMode.Create, true))
            zip.CreateEntry("RMS-Staging-Manager.exe").Open().Dispose();
        string Metadata(bool expired) => JsonSerializer.Serialize(new { artifacts = new[] { new {
            name = "RMS-Staging-Manager", id = 12, size_in_bytes = data.Length, expired,
            digest = "sha256:" + Convert.ToHexString(SHA256.HashData(data.ToArray())),
            workflow_run = new { id = 23, head_sha = build.Sha, head_branch = "master", head_repository_id = 2, repository_id = 2 }
        }}});
        Assert.Throws<InvalidDataException>(() => ManagerArtifact.Select(build, Metadata(true)));
        Assert.Throws<InvalidDataException>(() => ManagerArtifact.Select(build with { Run = 25 }, Metadata(false)));
        Assert.Throws<InvalidDataException>(() => ManagerArtifact.Select(build with { Sha = new string('b',40) }, Metadata(false)));
        ManagerArtifact Artifact() => ManagerArtifact.Select(build, Metadata(false));
        // Download leaves the stream at its end, as the CLI output was just written to it.
        void Extract(ManagerArtifact artifact) { data.Seek(0, SeekOrigin.End); artifact.Extract(data, FileAt("manager")); }
        Assert.Throws<InvalidDataException>(() => Extract(Artifact()));
        using (var zip = new ZipArchive(data, ZipArchiveMode.Update, true))
            using (var stream = zip.Entries.Single().Open()) stream.WriteByte(42);
        Assert.Throws<InvalidDataException>(() => Extract(Artifact() with { Hash = new string('0', 64) }));
        Extract(Artifact());
        Assert.Equal(new byte[] { 42 }, File.ReadAllBytes(FileAt("manager")));
        using (var zip = new ZipArchive(data, ZipArchiveMode.Update, true)) zip.CreateEntry("../extra");
        Assert.Throws<InvalidDataException>(() => Extract(Artifact()));
    }

    [Theory]
    [InlineData(140_249_917, true)] // Observed Windows artifact from PR 49.
    [InlineData(160 * 1024 * 1024 + 1, false)]
    public void ExecutableSizeIsCheckedSeparatelyFromZipSize(int size, bool accepted)
    {
        using var data = new MemoryStream();
        using (var zip = new ZipArchive(data, ZipArchiveMode.Create, true))
        using (var stream = zip.CreateEntry("RMS-Staging-Manager.exe", CompressionLevel.Fastest).Open())
        {
            var block = new byte[65536];
            for (int left = size; left > 0; left -= block.Length)
                stream.Write(block, 0, Math.Min(left, block.Length));
        }
        var artifact = new ManagerArtifact(1, data.Length, Convert.ToHexString(SHA256.HashData(data.ToArray())));
        var path = FileAt("manager");
        if (accepted)
        {
            artifact.Extract(data, path);
            Assert.Equal(size, new FileInfo(path).Length);
        }
        else
        {
            Assert.Throws<InvalidDataException>(() => artifact.Extract(data, path));
            Assert.False(File.Exists(path));
        }
    }

    [Fact]
    public void PruneKeepsNewestArchivesAndFailedRollbacks()
    {
        var folder = Directory.CreateDirectory(FileAt(".rms-staging-updater")).FullName;
        var names = Enumerable.Range(0, 5).Select(_ => Guid.NewGuid().ToString("N")).ToArray();
        foreach (var name in names)
            File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(folder, name)).FullName, "previous.bak"), "old");
        File.WriteAllText(Path.Combine(folder, names[0], "candidate.exe.failed"), "rejected");
        // Creation time cannot be set on Linux. Writing files updates the folder time, so set it last.
        for (int i = 0; i < names.Length; i++)
            Directory.SetLastWriteTimeUtc(Path.Combine(folder, names[i]), DateTime.UtcNow.AddHours(i - names.Length));
        Directory.CreateDirectory(Path.Combine(folder, "notes"));
        File.WriteAllText(Path.Combine(folder, "upgrade.exe"), "helper");
        UpdateArchive.Prune(folder, 2);
        Assert.True(Directory.Exists(Path.Combine(folder, names[0])));
        Assert.False(Directory.Exists(Path.Combine(folder, names[1])));
        Assert.False(Directory.Exists(Path.Combine(folder, names[2])));
        Assert.True(Directory.Exists(Path.Combine(folder, names[3])));
        Assert.True(Directory.Exists(Path.Combine(folder, names[4])));
        Assert.True(Directory.Exists(Path.Combine(folder, "notes")));
        Assert.True(File.Exists(Path.Combine(folder, "upgrade.exe")));
    }

    [Fact]
    public void RetryDelayAllowsDeploymentAfterFailedUpgrade()
    {
        var attempt = FileAt("attempt");
        File.WriteAllText(attempt, build.Sha);
        var now = File.GetLastWriteTimeUtc(attempt);
        Assert.False(UpdateAttempt.Due(attempt, build.Sha, now.AddMinutes(5)));
        Assert.True(UpdateAttempt.Due(attempt, build.Sha, now.AddHours(6)));
        Assert.True(UpdateAttempt.Due(attempt, new string('b', 40), now));
    }

    [Fact]
    public void FailureDetailsAvoidLeakingCredentials()
    {
        Assert.Contains("Docker", ScheduleResult.Describe(1));
        Assert.Contains("Validation", ScheduleResult.Describe(2));
        Assert.DoesNotContain("secret", ScheduleResult.Explain(new IOException("secret")));
    }
}
