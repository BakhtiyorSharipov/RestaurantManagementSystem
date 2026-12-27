using RestaurantManagementSystem.Operations.Core;
using System.Diagnostics;

using System.Text.Json;
using System.Text.RegularExpressions;
using RestaurantManagementSystem.Manager.Core;

namespace Rms.Staging;

internal record Dashboard(string Release, string Docker, string Api, string Database, string Client)
{
    internal static string Version(string root)
    {
        try
        {
            var lines = File.ReadLines(Path.Combine(root,".env.staging"));
            var line = lines.Single(l => l.StartsWith("RMS_VERSION=",StringComparison.Ordinal));
            if (Regex.IsMatch(line,@"^RMS_VERSION=\d+\.\d+\.\d+$")) return line.Split('=')[1];
        }
        catch (Exception) { }
        return "Unknown";
    }

    private static string ReleaseInfo(string version)
    {
        var logs = @"D:\RMS-Logs\Staging";
        var summary = $"Configured   {version}";
        try
        {
            using var data = JsonDocument.Parse(File.ReadAllText(Path.Combine(logs,$"release-{version}.json")));
            var sha = data.RootElement.GetProperty("commit").GetString() ?? "";
            if (Regex.IsMatch(sha,"^[0-9a-f]{40}$")) summary += "    ·    Commit " + sha[..8];
        }
        catch (Exception) { summary += "    ·    No release record"; }
        return summary + (File.Exists(Path.Combine(logs,"pending.json")) ? "    ·    Pending release" : "");
    }

    internal static async Task<string> DockerQuery(string cli, params string[] args)
    {
        var start = new ProcessStartInfo(cli)
        {
            UseShellExecute=false, CreateNoWindow=true, RedirectStandardOutput=true, RedirectStandardError=true
        };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(6));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { process.Kill(); throw; }
        await errors;
        if (process.ExitCode != 0) throw new IOException();
        return (await output).Trim();
    }

    public static async Task<Dashboard> Read(string root)
    {
        var version = Version(root);
        var release = ReleaseInfo(version);
        var docker = "Unavailable";
        try
        {
            var cli = DockerPaths.Current().Cli ?? throw new IOException();
            var pipe = await DockerQuery(cli,"context","inspect","desktop-linux","--format","{{.Endpoints.docker.Host}}");
            if (pipe != "npipe:////./pipe/dockerDesktopLinuxEngine") throw new IOException();
            const string host = "npipe:////./pipe/dockerDesktopLinuxEngine";
            docker = await DockerQuery(cli,"--host",host,"info","--format","{{.ServerVersion}}");
            var site = new Restaurant(Deployment.Staging,version);
            var snapshot = await new DockerHealth(new DesktopProbes(cli)).CheckAsync(site);
            if (snapshot.EngineError is Failure error) return new(release,error.ToString(),"Unknown","Unknown","Unknown");
            string Status(Service service)
            {
                var result = snapshot.Services.Single(s => s.Service == service);
                if (result.Container is not { } item) return result.Error?.ToString() ?? "Unknown";
                if (!string.Equals(item.WorkingDirectory,root,StringComparison.OrdinalIgnoreCase)) return "Check checkout";
                return service == Service.Frontend && item.Health == Health.Healthy ? "HTTP 200" : item.Health.ToString();
            }
            return new(release,docker,Status(Service.Api),Status(Service.Database),Status(Service.Frontend));
        }
        catch (Exception) { return new(release,docker,"Unknown","Unknown","Unknown"); }
    }
}
