using System.ComponentModel;
using System.Diagnostics;
using System.Net;

namespace RestaurantManagementSystem.Operations.Core;

public interface IProbes
{
    Task<string> PlatformAsync(CancellationToken token);
    Task<string> InspectAsync(Restaurant restaurant, Service service, CancellationToken token);
    Task<bool> FrontendAsync(Restaurant restaurant, CancellationToken token);
}

// The host supplies the resolved Docker Desktop CLI path. Never use shell or PATH lookup.
public sealed partial class DesktopProbes : IServiceControl
{
    private readonly string cli;
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
        { Timeout = TimeSpan.FromSeconds(4) };

    public DesktopProbes(string cli)
    {
        if (!Path.IsPathFullyQualified(cli) || !string.Equals(Path.GetFileName(cli), "docker.exe", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Expected an absolute Docker CLI path.", nameof(cli));
        this.cli = cli;
    }

    public Task<string> PlatformAsync(CancellationToken token) =>
        ReadAsync(Failure.Engine, token, "version", "--format", "{{.Server.Os}}/{{.Server.Arch}}");

    public Task<string> InspectAsync(Restaurant restaurant, Service service, CancellationToken token) =>
        ReadAsync(Failure.Container, token, "container", "inspect", restaurant.Name(service));

    public async Task<bool> FrontendAsync(Restaurant restaurant, CancellationToken token)
    {
        using var response = await Http.GetAsync(restaurant.Frontend, HttpCompletionOption.ResponseHeadersRead, token);
        return response.StatusCode == HttpStatusCode.OK;
    }

    private Task<string> ReadAsync(Failure failure, CancellationToken token, params string[] args) =>
        ExecuteAsync(failure, token, false, args);

    private async Task<string> ExecuteAsync(Failure failure, CancellationToken token, bool logs, params string[] args)
    {
        token.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(cli)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var key in new[] { "DOCKER_HOST", "DOCKER_CONTEXT", "DOCKER_TLS", "DOCKER_TLS_VERIFY", "DOCKER_CERT_PATH" })
            start.Environment.Remove(key);
        start.ArgumentList.Add("--host=npipe:////./pipe/dockerDesktopLinuxEngine");
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(failure == Failure.Start ? 60 : 15));
        using var process = new Process { StartInfo = start };
        try
        {
            if (!process.Start()) throw new OperationFailure(Failure.Cli);
            // Inspect output can contain credentials. Neither stream belongs in logs or exceptions.
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var errors = process.StandardError.ReadToEndAsync(timeout.Token);
            await Task.WhenAll(output, errors, process.WaitForExitAsync(timeout.Token));
            if (process.ExitCode != 0) throw new OperationFailure(failure);
            return logs ? await output + "\n" + await errors : (await output).Trim();
        }
        catch (OperationCanceledException)
        {
            try { if (!process.HasExited) process.Kill(true); }
            catch (Exception e) when (e is InvalidOperationException or Win32Exception) { }
            token.ThrowIfCancellationRequested();
            throw new OperationFailure(Failure.Timeout);
        }
        catch (Exception e) when (e is Win32Exception or IOException)
        {
            throw new OperationFailure(Failure.Cli);
        }
    }
}

public sealed record Diagnostic(DateTimeOffset Timestamp, Deployment Environment, Service? Service, int Attempt, Failure? Error, Health? Health);
public sealed record ServiceStatus(Service Service, Container? Container, Failure? Error);
public sealed record Snapshot(Failure? EngineError, IReadOnlyList<ServiceStatus> Services)
{
    public bool Ready => EngineError == null && Services.Count == 3 &&
        Services.All(s => s.Error == null && s.Container?.Health == Health.Healthy);
}

public sealed class DockerHealth(IProbes probes, IProgress<Diagnostic>? diagnostics = null)
{
    public async Task<Snapshot> CheckAsync(Restaurant restaurant, int engineAttempts = 1, CancellationToken token = default)
    {
        if (engineAttempts is < 1 or > 10) throw new ArgumentOutOfRangeException(nameof(engineAttempts));
        void Report(Service? service, int attempt, Failure? error, Health? health = null) =>
            diagnostics?.Report(new(DateTimeOffset.UtcNow, restaurant.Environment, service, attempt, error, health));

        for (var attempt = 1; ; attempt++)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (await probes.PlatformAsync(token) != "linux/amd64") throw new OperationFailure(Failure.Platform);
                Report(null, attempt, null);
                break;
            }
            catch (OperationFailure e)
            {
                Report(null, attempt, e.Reason);
                if (attempt >= engineAttempts || e.Reason is not (Failure.Engine or Failure.Timeout))
                    return new(e.Reason, []);
                await Task.Delay(TimeSpan.FromSeconds(Math.Min(attempt, 5)), token);
            }
        }

        var results = new List<ServiceStatus>();
        foreach (var service in Enum.GetValues<Service>())
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var container = restaurant.Inspect(service, await probes.InspectAsync(restaurant, service, token));
                if (service == Service.Frontend && container.Health == Health.Unknown)
                {
                    bool available;
                    try { available = await probes.FrontendAsync(restaurant, token); }
                    catch (Exception e) when (!token.IsCancellationRequested && e is HttpRequestException or OperationCanceledException)
                    {
                        available = false;
                    }
                    container = container with { Health = available ? Health.Healthy : Health.Unreachable };
                }
                Report(service, 1, null, container.Health);
                results.Add(new(service, container, null));
            }
            catch (OperationFailure e)
            {
                Report(service, 1, e.Reason);
                results.Add(new(service, null, e.Reason));
            }
        }
        return new(null, results.AsReadOnly());
    }
}
