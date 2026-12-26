using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using RestaurantManagementSystem.Manager.Core;

namespace Rms.Staging;

internal record Dashboard(string Release, string Docker, string Api, string Database, string Client)
{
    private static readonly HttpClient Local = new(new HttpClientHandler { UseProxy=false, AllowAutoRedirect=false })
        { Timeout = TimeSpan.FromSeconds(3) };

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

    private static async Task<string> DockerQuery(string cli, params string[] args)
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
            var output = await DockerQuery(cli,"--host",host,"inspect","--type","container","--format",
                "{{.Name}}|{{.Config.Image}}|{{.State.Status}}|{{if .State.Health}}{{.State.Health.Status}}{{end}}",
                "rms-staging-api-1","rms-staging-db-1","rms-staging-client-1");
            string Status(string service, string image)
            {
                var fields = output.Split('\n').Select(s => s.Trim().Split('|')).Single(f => f[0] == $"/rms-staging-{service}-1");
                if (fields[1] != image) return "Check image";
                if (fields[2] != "running") return fields[2];
                return fields[3] == "" ? "Running" : fields[3];
            }
            var client = Status("client","rms-client-staging:"+version);
            if (client == "Running")
            {
                try
                {
                    using var response = await Local.GetAsync("http://127.0.0.1:8081/",HttpCompletionOption.ResponseHeadersRead);
                    client = "HTTP " + (int)response.StatusCode;
                }
                catch (Exception) { client = "Unreachable"; }
            }
            return new(release,docker,Status("api","rms-api-staging:"+version),Status("db","postgres:16-alpine"),client);
        }
        catch (Exception) { return new(release,docker,"Unknown","Unknown","Unknown"); }
    }
}
