namespace RestaurantManagementSystem.Operations.Core;

public sealed class AgentDisabledException : Exception;
public enum AgentState { Starting, LaunchingDocker, WaitingForDocker, CheckingServices, Recovering, Ready, Deferred, Attention, Stopped }
public sealed record AgentEvent(AgentState State, Failure? Error = null);

// The host supplies the local installation and deployment gate. Tests never need a daemon or Windows.
public interface IAgentHost
{
    IProbes Probes { get; }
    Restaurant Current();
    Task<bool> ReadyAsync(Restaurant site, CancellationToken token);
    Task LaunchAsync(Restaurant site, CancellationToken token);
    Task RecoverAsync(Restaurant site, CancellationToken token);
    void Report(AgentEvent update);
}

public sealed class AgentSupervisor(IAgentHost host, Func<TimeSpan, CancellationToken, Task>? delay = null)
{
    private readonly Func<TimeSpan, CancellationToken, Task> wait = delay ?? Task.Delay;
    private AgentEvent? last;

    private void Report(AgentState state, Failure? error = null)
    {
        var update = new AgentEvent(state, error);
        if (last == update) return;
        host.Report(update);
        last = update;
    }

    private static Restaurant Production(Restaurant site) => site.Environment == Deployment.Production
        ? site : throw new OperationFailure(Failure.Identity);

    public async Task RunAsync(CancellationToken token)
    {
        Report(AgentState.Starting);
        var first = true;
        var misses = 0;
        var failedRecovery = false;
        // Slow disks and WSL cold starts can exceed one engine wait. Retry those before asking for attention.
        var slowStarts = 0;
        // A normal update holds the pending marker for minutes. Much longer means it was interrupted.
        var pendingTicks = 0;
        try
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    var site = Production(host.Current());
                    pendingTicks = 0;
                    if (await host.ReadyAsync(site, token))
                    {
                        misses = 0;
                        slowStarts = 0;
                        failedRecovery = false;
                        first = false;
                        Report(AgentState.Ready);
                    }
                    else if (!failedRecovery && (first || ++misses >= 2))
                    {
                        await RestoreAsync(site, token);
                        misses = 0;
                        first = false;
                        Report(AgentState.Ready);
                    }
                }
                catch (OperationFailure e) when (e.Reason is Failure.Pending or Failure.Busy or Failure.Version)
                {
                    // Never race an update. Re-read the release on the next tick.
                    misses = 0;
                    if (e.Reason == Failure.Pending && ++pendingTicks == InterruptedAfterTicks)
                        Report(AgentState.Attention, Failure.Pending);
                    else Report(AgentState.Deferred, e.Reason);
                }
                catch (OperationFailure e) when (e.Reason is Failure.Timeout or Failure.Engine && ++slowStarts < SlowStartAttempts)
                {
                    first = true;
                    Report(AgentState.WaitingForDocker, e.Reason);
                }
                catch (OperationFailure e)
                {
                    failedRecovery = true;
                    Report(AgentState.Attention, e.Reason);
                }
                catch (AgentDisabledException) { break; }
                catch (OperationCanceledException) when (!token.IsCancellationRequested && ++slowStarts < SlowStartAttempts)
                {
                    first = true;
                    Report(AgentState.WaitingForDocker, Failure.Timeout);
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested)
                {
                    failedRecovery = true;
                    Report(AgentState.Attention, Failure.Timeout);
                }
                // After a failed recovery, continue read-only checks until healthy again.
                await wait(TimeSpan.FromSeconds(60), token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally { Report(AgentState.Stopped); }
    }

    public const int SlowStartAttempts = 3;
    public const int InterruptedAfterTicks = 20; // one tick a minute
    public const int EngineChecks = 120; // 5 seconds apart: up to 10 minutes per attempt

    private async Task RestoreAsync(Restaurant site, CancellationToken token)
    {
        Report(AgentState.CheckingServices);
        await WaitForEngineAsync(site, host.Probes, token);
        token.ThrowIfCancellationRequested();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromMinutes(4));
        Report(AgentState.Recovering);
        await host.RecoverAsync(site, deadline.Token);
    }

    private async Task WaitForEngineAsync(Restaurant site, IProbes docker, CancellationToken token)
    {
        Production(site);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(5 * EngineChecks + 60));
        var ct = deadline.Token;
        for (var i = 0; i < EngineChecks; i++)
        {
            ct.ThrowIfCancellationRequested();
            if (Production(host.Current()).Version != site.Version) throw new OperationFailure(Failure.Version);
            try
            {
                if (await docker.PlatformAsync(ct) != "linux/amd64") throw new OperationFailure(Failure.Platform);
                return;
            }
            catch (OperationFailure e) when (e.Reason is Failure.Engine or Failure.Timeout)
            {
                if (i == 0)
                {
                    Report(AgentState.LaunchingDocker);
                    await host.LaunchAsync(site, ct);
                }
                Report(AgentState.WaitingForDocker);
                await wait(TimeSpan.FromSeconds(5), ct);
            }
        }
        throw new OperationFailure(Failure.Timeout);
    }
}
