using System.Text.Json;
using System.Text.RegularExpressions;

namespace RestaurantManagementSystem.Operations.Core;

public enum Deployment { Production, Staging }
public enum Service { Database, Api, Frontend }
public enum Health { Stopped, Starting, Healthy, Unhealthy, Unknown, Unreachable, Paused, Restarting }
public enum Failure { Engine, Platform, Container, Identity, Volume, InvalidResponse, Timeout, Busy, Interrupted, Cli, Start, Exited, Health, Pending, Version }
public sealed class OperationFailure(Failure reason) : Exception(reason.ToString())
{
    public Failure Reason { get; } = reason;
}

public sealed record Container(string Id, Health Health, string? WorkingDirectory = null);

public sealed class Restaurant
{
    public Deployment Environment { get; }
    public string Version { get; }
    private bool Staging => Environment == Deployment.Staging;
    public string Project => Staging ? "rms-staging" : "restaurantmanagementsystem";
    public string MutexName => @"Global\RMS-deploy-" + Project;
    public Uri Frontend => new(Staging ? "http://127.0.0.1:8081/" : "http://127.0.0.1:8080/");

    public Restaurant(Deployment environment, string version)
    {
        if (!Enum.IsDefined(environment)) throw new ArgumentOutOfRangeException(nameof(environment));
        if (!Regex.IsMatch(version, @"\A[0-9]+\.[0-9]+\.[0-9]+\z"))
            throw new ArgumentException("Expected a numeric release version.", nameof(version));
        Environment = environment;
        Version = version;
    }

    private static string Key(Service service) => service switch
    {
        Service.Database => "db",
        Service.Api => "api",
        Service.Frontend => "client",
        _ => throw new ArgumentOutOfRangeException(nameof(service))
    };

    public string Name(Service service) => Staging ? $"rms-staging-{Key(service)}-1" : $"rms-{Key(service)}";

    public Container Inspect(Service service, string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowDuplicateProperties = false });
            var items = doc.RootElement;
            if (items.GetArrayLength() != 1) throw new OperationFailure(Failure.InvalidResponse);
            var item = items[0];
            var config = item.GetProperty("Config");
            var labels = config.GetProperty("Labels");
            var id = item.GetProperty("Id").GetString() ?? "";
            var image = service == Service.Database ? "postgres:16-alpine"
                : $"rms-{Key(service)}{(Staging ? "-staging" : "")}:{Version}";
            if (!Regex.IsMatch(id, @"\A[a-f0-9]{64}\z") ||
                item.GetProperty("Name").GetString() != "/" + Name(service) ||
                labels.GetProperty("com.docker.compose.project").GetString() != Project ||
                labels.GetProperty("com.docker.compose.service").GetString() != Key(service) ||
                config.GetProperty("Image").GetString() != image)
                throw new OperationFailure(Failure.Identity);

            if (service != Service.Frontend)
            {
                var db = service == Service.Database;
                var destination = db ? "/var/lib/postgresql/data" : "/app/wwwroot/uploads";
                var expected = Project + (Staging ? "_staging_" : "_") + (db ? "postgres_data" : "restaurant_uploads");
                var mounts = item.GetProperty("Mounts").EnumerateArray()
                    .Where(m => m.GetProperty("Destination").GetString() == destination).ToArray();
                if (mounts.Length != 1 || mounts[0].GetProperty("Type").GetString() != "volume" ||
                    mounts[0].GetProperty("Name").GetString() != expected)
                    throw new OperationFailure(Failure.Volume);
            }

            var state = item.GetProperty("State");
            var health = state.GetProperty("Status").GetString() switch
            {
                "paused" => Health.Paused,
                "restarting" => Health.Restarting,
                "exited" or "created" => Health.Stopped,
                "running" when state.GetProperty("Running").GetBoolean() => Health.Unknown,
                _ => Health.Unreachable
            };
            if (health == Health.Unknown && service != Service.Frontend && state.TryGetProperty("Health", out var check))
                health = check.GetProperty("Status").GetString() switch
                {
                    "healthy" => Health.Healthy,
                    "starting" => Health.Starting,
                    "unhealthy" => Health.Unhealthy,
                    _ => Health.Unknown
                };
            return new(id, health, labels.TryGetProperty("com.docker.compose.project.working_dir", out var working)
                ? working.GetString() : null);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new OperationFailure(Failure.InvalidResponse);
        }
    }
}
