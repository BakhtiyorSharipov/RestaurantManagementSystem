using System.Text.RegularExpressions;

namespace RestaurantManagementSystem.Operations.Core;

public interface IServiceControl : IProbes
{
    Task StartAsync(string id, bool restart, CancellationToken token);
    Task<string> ImageAsync(Service service, Version version, CancellationToken token);
    Task<string> LogsAsync(string id, CancellationToken token);
}

public sealed partial class DesktopProbes
{
    private static string Id(string value) => Regex.IsMatch(value, @"\A[a-f0-9]{64}\z")
        ? value : throw new OperationFailure(Failure.Identity);

    Task IServiceControl.StartAsync(string id, bool restart, CancellationToken token) =>
        ReadAsync(Failure.Start, token, restart ? "restart" : "start", Id(id));

    public Task<string> ImageAsync(Service service, Version version, CancellationToken token)
    {
        var image = service switch
        {
            Service.Api => "rms-api",
            Service.Frontend => "rms-client",
            _ => throw new ArgumentOutOfRangeException(nameof(service))
        };
        return ReadAsync(Failure.Identity, token, "image", "inspect", "--format", "{{.Id}}", $"{image}:{version}");
    }

    public Task<string> LogsAsync(string id, CancellationToken token) =>
        ExecuteAsync(Failure.Container, token, true, "logs", "--timestamps", "--tail", "200", Id(id));
}

// Caller holds the deployment gate. Validate all three identities before the first write.
public sealed class ServiceControl(Restaurant site, string root, IServiceControl docker)
{
    public async Task<Container> ReadAsync(Service service, CancellationToken token)
    {
        var item = site.Inspect(service, await docker.InspectAsync(site, service, token));
        if (!string.Equals(item.WorkingDirectory, root, StringComparison.OrdinalIgnoreCase) ||
            item.Health is Health.Paused or Health.Unreachable)
            throw new OperationFailure(Failure.Identity);
        return item;
    }

    public async Task RestoreAsync(bool restartApps, Action checkRelease, CancellationToken token, IReadOnlyList<Container>? reviewed = null)
    {
        if (await docker.PlatformAsync(token) != "linux/amd64") throw new OperationFailure(Failure.Platform);
        var services = new[] { Service.Database, Service.Api, Service.Frontend };
        var ids = new Dictionary<Service,string>();
        foreach (var service in services)
        {
            var item = await ReadAsync(service, token);
            if (reviewed != null && (reviewed.Count != services.Length || reviewed[ids.Count] != item))
                throw new OperationFailure(Failure.Identity);
            ids.Add(service, item.Id);
        }

        async Task<Health> Check(Service service, CancellationToken ct)
        {
            var item = await ReadAsync(service, ct);
            if (item.Id != ids[service]) throw new OperationFailure(Failure.Identity);
            if (service != Service.Frontend || item.Health != Health.Unknown) return item.Health;
            try { return await docker.FrontendAsync(site, ct) ? Health.Healthy : Health.Unreachable; }
            catch (Exception e) when (!ct.IsCancellationRequested && e is HttpRequestException or OperationCanceledException)
            {
                return Health.Unreachable;
            }
        }

        foreach (var service in services)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromSeconds(65));
            var ct = deadline.Token;
            var started = false;
            while (true)
            {
                var health = await Check(service, ct);
                if (restartApps && service == Service.Database && health != Health.Healthy)
                    throw new OperationFailure(Failure.Health);
                if (reviewed != null && !started && (health == Health.Stopped) != (reviewed[(int)service].Health == Health.Stopped))
                    throw new OperationFailure(Failure.Identity);
                var restart = restartApps && service != Service.Database && !started;
                if (restart || health == Health.Stopped)
                {
                    if (started) throw new OperationFailure(Failure.Exited);
                    checkRelease();
                    await docker.StartAsync(ids[service], restart, ct);
                    started = true;
                }
                else if (health == Health.Healthy) break;
                await Task.Delay(TimeSpan.FromSeconds(2), ct);
            }
        }
        foreach (var service in services)
            if (await Check(service, token) != Health.Healthy) throw new OperationFailure(Failure.Health);
        checkRelease();
    }
}
