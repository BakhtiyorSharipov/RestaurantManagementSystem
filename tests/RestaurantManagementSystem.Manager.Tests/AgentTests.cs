using RestaurantManagementSystem.Manager.Core;
using RestaurantManagementSystem.Operations.Core;

namespace RestaurantManagementSystem.Manager.Tests;

public sealed class AgentTests
{
    private sealed class Simulation(params bool[] checks) : IAgentHost, IProbes
    {
        private readonly Queue<bool> states = new(checks);
        public int Starts, Repairs, Waits, Offline, Pending, Busy;
        public bool Fault, WrongPlatform, Staging, DisableWhileWaiting;
        public readonly List<AgentEvent> Events = [];
        private readonly CancellationTokenSource stop = new();
        public IProbes Probes => this;
        public Restaurant Current()
        {
            if (DisableWhileWaiting && Waits > 0) throw new AgentDisabledException();
            if (Pending-- > 0) throw new OperationFailure(Failure.Pending);
            return new(Staging ? Deployment.Staging : Deployment.Production, "1.0.26");
        }
        public Task<bool> ReadyAsync(Restaurant site, CancellationToken token) => Task.FromResult(states.Dequeue());
        public Task LaunchAsync(Restaurant site, CancellationToken token)
        {
            Starts++;
            return Task.CompletedTask;
        }
        public Task RecoverAsync(Restaurant site, CancellationToken token)
        {
            if (Busy-- > 0) throw new OperationFailure(Failure.Busy);
            Repairs++;
            if (Fault) throw new OperationFailure(Failure.Identity);
            return Task.CompletedTask;
        }
        public void Report(AgentEvent update) => Events.Add(update);
        public Task<string> PlatformAsync(CancellationToken token) => Offline-- > 0
            ? throw new OperationFailure(Failure.Engine) : Task.FromResult(WrongPlatform ? "windows/amd64" : "linux/amd64");
        public Task<string> InspectAsync(Restaurant r, Service s, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> FrontendAsync(Restaurant r, CancellationToken ct) => throw new NotSupportedException();
        private Task Delay(TimeSpan delay, CancellationToken token)
        {
            if (delay == TimeSpan.FromSeconds(5)) Waits++;
            else if (states.Count == 0 || Staging) stop.Cancel();
            return Task.CompletedTask;
        }
        public Task Run() => new AgentSupervisor(this, Delay).RunAsync(stop.Token);
    }

    [Fact]
    public async Task FreshSignInAfterRestartRechecksDockerAndAvoidsUnnecessaryRecovery()
    {
        var installed = new Simulation(true);
        await installed.Run();
        var restarted = new Simulation(false, true) { Offline = 2 };
        await restarted.Run();
        var alreadyRunning = new Simulation(true);
        await alreadyRunning.Run();
        Assert.Equal((0, 0), (installed.Starts, installed.Repairs));
        Assert.Equal((1, 1), (restarted.Starts, restarted.Repairs));
        Assert.Equal((0, 0), (alreadyRunning.Starts, alreadyRunning.Repairs));
        Assert.All(new[] { installed, restarted, alreadyRunning },
            host => Assert.Contains(new AgentEvent(AgentState.Ready), host.Events));
    }

    [Fact]
    public async Task SlowEngineLaunchesOnceThenRecovers()
    {
        var host = new Simulation(false, true) { Offline = 4 };
        await host.Run();
        Assert.Equal((1,4,1), (host.Starts, host.Waits, host.Repairs));
        Assert.Contains(new AgentEvent(AgentState.Ready), host.Events);
        Assert.Equal(AgentState.Stopped, host.Events.Last().State);
    }

    [Fact]
    public async Task OptOutWhileDockerStartsCancelsRemainingWork()
    {
        var host = new Simulation(false) { Offline = 1, DisableWhileWaiting = true };
        await host.Run();
        Assert.Equal(1, host.Starts);
        Assert.Equal(0, host.Repairs);
        Assert.Equal(AgentState.Stopped, host.Events.Last().State);
        Assert.DoesNotContain(host.Events, e => e.State == AgentState.Attention);
    }

    [Fact]
    public async Task TimeoutRetriesABoundedNumberOfTimes()
    {
        var host = new Simulation(false, false, false, false, false) { Offline = 10_000 };
        await host.Run();
        var attempts = AgentSupervisor.SlowStartAttempts;
        Assert.Equal((attempts, attempts * AgentSupervisor.EngineChecks, 0), (host.Starts, host.Waits, host.Repairs));
        Assert.Contains(new AgentEvent(AgentState.Attention, Failure.Timeout), host.Events);
    }

    [Fact]
    public async Task VerySlowDockerStartRecoversOnTheNextAttemptWithoutAttention()
    {
        var host = new Simulation(false, false, true) { Offline = AgentSupervisor.EngineChecks + 10 };
        await host.Run();
        Assert.Equal((2, 1), (host.Starts, host.Repairs));
        Assert.DoesNotContain(host.Events, e => e.State == AgentState.Attention);
        Assert.Contains(new AgentEvent(AgentState.Ready), host.Events);
    }

    [Fact]
    public async Task IgnoreSingleTransientMissButRecoverSustainedOutage()
    {
        var host = new Simulation(true, false, true, false, false, true);
        await host.Run();
        Assert.Equal((0,1), (host.Starts, host.Repairs));
    }

    [Fact]
    public async Task FailedRecoveryDisarmsUntilHealthy()
    {
        var host = new Simulation(false, false, false, false, false) { Fault = true };
        await host.Run();
        Assert.Equal(1, host.Repairs);
        Assert.Contains(new AgentEvent(AgentState.Attention, Failure.Identity), host.Events);
    }

    [Fact]
    public async Task LongPendingUpdateAsksForResolutionOnce()
    {
        var ticks = AgentSupervisor.InterruptedAfterTicks + 5;
        var host = new Simulation(Enumerable.Repeat(true, 1).ToArray()) { Pending = ticks };
        await host.Run();
        Assert.Single(host.Events, e => e == new AgentEvent(AgentState.Attention, Failure.Pending));
        Assert.Contains(new AgentEvent(AgentState.Ready), host.Events);
    }

    [Fact]
    public async Task DeferDuringDeploymentAndRecheck()
    {
        var host = new Simulation(false, false) { Pending = 1, Busy = 1 };
        await host.Run();
        Assert.Contains(new AgentEvent(AgentState.Deferred, Failure.Pending), host.Events);
        Assert.Contains(new AgentEvent(AgentState.Deferred, Failure.Busy), host.Events);
        Assert.Equal(1, host.Repairs);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RejectOtherTargets(bool staging)
    {
        var host = new Simulation(false) { Staging = staging, WrongPlatform = !staging };
        await host.Run();
        Assert.Equal((0,0), (host.Starts, host.Repairs));
        Assert.Contains(host.Events, e => e.State == AgentState.Attention);
    }

    [Fact]
    public void OwnershipAndLegacyStartupAreDistinct()
    {
        var manager = Path.GetFullPath("RMS-Manager.exe");
        Assert.Equal(StartupMode.Off, AgentRegistration.Classify(manager, null));
        Assert.Equal(StartupMode.Legacy, AgentRegistration.Classify(manager, $"\"{manager}\" --startup"));
        Assert.Equal(StartupMode.Agent, AgentRegistration.Classify(manager, AgentRegistration.Command(manager)));
        Assert.Equal(StartupMode.Conflict, AgentRegistration.Classify(manager, AgentRegistration.Command(manager) + " extra"));
    }

    [Fact]
    public void AgentGuardsPendingAndAmbiguousReleasesAndRedactsHistory()
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var root = Directory.CreateDirectory(Path.Combine(temp.FullName, "RMS")).FullName;
            var logs = Directory.CreateDirectory(Path.Combine(root + "-Logs", "Production")).FullName;
            var env = Path.Combine(root, ".env");
            File.WriteAllText(env, "RMS_VERSION=1.0.26");
            Assert.Equal("1.0.26", AgentRegistration.ReadRelease(root).Version);
            File.AppendAllText(env, "\nexport RMS_VERSION=1.0.25");
            Assert.Equal(Failure.Version, Assert.Throws<OperationFailure>(() => AgentRegistration.ReadRelease(root)).Reason);
            File.WriteAllText(Path.Combine(logs,"pending-release.json"), "{}");
            Assert.Equal(Failure.Pending, Assert.Throws<OperationFailure>(() => AgentRegistration.ReadRelease(root)).Reason);
            AgentJournal.Write(root, new(AgentState.Attention, Failure.Volume));
            File.AppendAllText(Path.Combine(logs, "agent.log"), "untrusted|password|private\n");
            Assert.Contains("Attention (Volume)", Assert.Single(AgentJournal.Recent(root)));
        }
        finally { temp.Delete(true); }
    }

    [Fact]
    public void RepairInstallsBothAndFailedUpgradeRestoresAgent()
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var root = Path.Combine(temp.FullName,"RMS");
            var scripts = Directory.CreateDirectory(Path.Combine(root,"scripts")).FullName;
            File.WriteAllText(Path.Combine(scripts, "kit-format.txt"), "native-v2");
            File.WriteAllText(Path.Combine(scripts, "restaurant-release.json"), "{}");
            File.WriteAllText(Path.Combine(root, "docker-compose.yml"), "fixture");
            File.WriteAllText(Path.Combine(root, ".env"), "RMS_VERSION=1.0.26");
            var manager = Path.Combine(root, "Manager", "RMS-Manager.exe");
            var agent = AgentRegistration.PathFor(manager);
            ManagerFiles.InstallPair(root, [1], [2], fresh: true);
            ManagerFiles.VerifyInstallation(agent);
            Assert.Throws<InvalidDataException>(() => ManagerFiles.InstallPair(root, [3], [4], fresh: true));
            if (OperatingSystem.IsWindows())
            {
                using var locked = File.OpenRead(manager);
                Assert.ThrowsAny<IOException>(() => ManagerFiles.InstallPair(root, [3], [4]));
                Assert.Equal(new byte[] { 2 }, File.ReadAllBytes(agent));
                ManagerFiles.VerifyInstallation(agent);
            }
            File.Delete(agent);
            ManagerFiles.InstallPair(root, [5], [6]);
            ManagerFiles.VerifyInstallation(manager);
            ManagerFiles.VerifyInstallation(agent);
            Assert.Equal(new byte[] { 6 }, File.ReadAllBytes(agent));
            Assert.Equal("RMS_VERSION=1.0.26", File.ReadAllText(Path.Combine(root,".env")));
        }
        finally { temp.Delete(true); }
    }
}
