using System.Text.Json;
using RestaurantManagementSystem.Operations.Core;

namespace RestaurantManagementSystem.Operations.Tests;

public sealed class OperationsCoreTests
{
    private static readonly Restaurant Prod = new(Deployment.Production, "1.0.26");
    private static readonly Restaurant Stage = new(Deployment.Staging, "1.0.26");

    internal static string Fixture(Service service, bool staging = false)
    {
        var key = service switch { Service.Database => "db", Service.Api => "api", _ => "client" };
        var project = staging ? "rms-staging" : "restaurantmanagementsystem";
        var db = service == Service.Database;
        var prefix = staging ? "rms-staging_staging_" : "restaurantmanagementsystem_";
        return JsonSerializer.Serialize(new[] { new
        {
            Id = new string('a',64),
            Name = staging ? $"/rms-staging-{key}-1" : $"/rms-{key}",
            Config = new
            {
                Env = new[] { "SECRET=never-log" },
                Image = db ? "postgres:16-alpine" : staging ? $"rms-{key}-staging:1.0.26" : $"rms-{key}:1.0.26",
                Labels = new Dictionary<string,string>
                {
                    ["com.docker.compose.project"] = project, ["com.docker.compose.service"] = key
                }
            },
            Mounts = new[] { new
            {
                Type = "volume", Name = prefix + (db ? "postgres_data" : "restaurant_uploads"),
                Destination = db ? "/var/lib/postgresql/data" : "/app/wwwroot/uploads"
            } },
            State = new { Status = "running", Running = true, Health = new { Status = "healthy" } }
        } });
    }

    private sealed class Fake : IProbes, IProgress<Diagnostic>
    {
        public int Calls;
        public int Failures;
        public bool Online = true;
        public string Platform = "linux/amd64";
        public List<Diagnostic> Events { get; } = [];
        public void Report(Diagnostic item) => Events.Add(item);
        public Task<string> PlatformAsync(CancellationToken token) =>
            ++Calls <= Failures ? throw new OperationFailure(Failure.Engine) : Task.FromResult(Platform);
        public Task<string> InspectAsync(Restaurant restaurant, Service service, CancellationToken token) =>
            Task.FromResult(Fixture(service, restaurant == Stage));
        public Task<bool> FrontendAsync(Restaurant restaurant, CancellationToken token) => Task.FromResult(Online);
    }

    [Fact]
    public async Task SeparateTargets()
    {
        Assert.Equal(@"Global\RMS-deploy-restaurantmanagementsystem", Prod.MutexName);
        Assert.Equal(@"Global\RMS-deploy-rms-staging", Stage.MutexName);
        Assert.Equal(8080, Prod.Frontend.Port);
        Assert.Equal(8081, Stage.Frontend.Port);
        var fake = new Fake();
        var reader = new DockerHealth(fake, fake);
        Assert.True((await reader.CheckAsync(Prod)).Ready);
        Assert.True((await reader.CheckAsync(Stage)).Ready);
        Assert.DoesNotContain("never-log", JsonSerializer.Serialize(fake.Events));
        Assert.Throws<OperationFailure>(() => Prod.Inspect(Service.Database, Fixture(Service.Database, true)));
    }

    [Theory]
    [InlineData("1.0.26", "1.0.25", Failure.Identity)]
    [InlineData("restaurant_uploads", "other", Failure.Volume)]
    [InlineData("volume", "bind", Failure.Volume)]
    [InlineData("/rms-api", "/other", Failure.Identity)]
    [InlineData("aaaaaaaa", "XXXXXXXX", Failure.Identity)]
    [InlineData("Config", "Missing", Failure.InvalidResponse)]
    public void RejectUnexpectedIdentity(string from, string to, Failure error)
    {
        var json = Fixture(Service.Api).Replace(from, to);
        var exception = Assert.Throws<OperationFailure>(() => Prod.Inspect(Service.Api, json));
        Assert.Equal(error, exception.Reason);
        Assert.DoesNotContain("never-log", exception.ToString());
    }

    [Theory]
    [InlineData("paused", Health.Paused)]
    [InlineData("exited", Health.Stopped)]
    [InlineData("restarting", Health.Restarting)]
    [InlineData("dead", Health.Unreachable)]
    public void NeverReportStaleHealth(string status, Health expected) =>
        Assert.Equal(expected, Prod.Inspect(Service.Api, Fixture(Service.Api).Replace("running",status)).Health);

    [Fact]
    public async Task RetryOnlyTransientErrors()
    {
        var fake = new Fake { Failures = 1, Online = false };
        var reader = new DockerHealth(fake, fake);
        var result = await reader.CheckAsync(Prod, 2);
        Assert.False(result.Ready);
        Assert.Equal(2, fake.Calls);
        Assert.Equal(Health.Unreachable, result.Services.Single(s => s.Service == Service.Frontend).Container?.Health);
        fake.Platform = "windows/amd64";
        Assert.Equal(Failure.Platform, (await reader.CheckAsync(Prod, 5)).EngineError);
        Assert.Equal(3, fake.Calls);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reader.CheckAsync(Stage, token: new(true)));
        Assert.Equal(3, fake.Calls);
    }

    [Fact]
    public async Task MissingEngineStopsAtLimit()
    {
        var fake = new Fake { Failures = 10 };
        var result = await new DockerHealth(fake, fake).CheckAsync(Stage);
        Assert.Equal(Failure.Engine, result.EngineError);
        Assert.False(result.Ready);
        Assert.Empty(result.Services);
        Assert.Single(fake.Events);
    }

    [Fact]
    public void RejectAmbiguousInput()
    {
        Assert.Throws<ArgumentException>(() => new Restaurant(Deployment.Staging, "1.0.26\n"));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Restaurant((Deployment)42, "1.0.26"));
        Assert.Throws<ArgumentException>(() => new DesktopProbes("docker.exe"));
        foreach (var json in new[] { "[]", "null", "[{\"Id\":0,\"Id\":1}]", "[{}]", "malformed" })
            Assert.Equal(Failure.InvalidResponse, Assert.Throws<OperationFailure>(() => Stage.Inspect(Service.Api, json)).Reason);
    }

    [Fact]
    public async Task IntegrityUsesTrustedDigest()
    {
        var file = Path.GetTempFileName();
        var digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Array.Empty<byte>()));
        try
        {
            Assert.Equal(Integrity.Verified, await Installation.CheckAsync(file, digest));
            await File.WriteAllTextAsync(file, "changed");
            Assert.Equal(Integrity.Mismatch, await Installation.CheckAsync(file, digest));
        }
        finally { File.Delete(file); }
        Assert.Equal(Integrity.Missing, await Installation.CheckAsync(file, digest));
    }

    [Fact]
    public async Task GateRejectsOverlapAndReleasesAfterFailure()
    {
        var name = "RMS-test-" + Guid.NewGuid().ToString("N");
        await Assert.ThrowsAsync<IOException>(() => MaintenanceGate.RunNamedAsync(name, async _ =>
        {
            await Task.Yield();
            var error = await Assert.ThrowsAsync<OperationFailure>(() =>
                MaintenanceGate.RunNamedAsync(name, _ => Task.CompletedTask));
            Assert.Equal(Failure.Busy, error.Reason);
            throw new IOException();
        }));
        await MaintenanceGate.RunNamedAsync(name, _ => Task.CompletedTask);
    }
}
