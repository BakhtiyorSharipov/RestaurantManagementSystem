using RestaurantManagementSystem.Operations.Core;
using System.Net.Http;
using RestaurantManagementSystem.Manager.Core;

namespace Rms.Staging;

internal static class Operations
{
    private static readonly HttpClient GitHub = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        BaseAddress = new Uri($"https://api.github.com/repos/{BuildInfo.Repo}/"),
        DefaultRequestHeaders = { { "User-Agent","RMS-Staging-Manager" } },
        Timeout = TimeSpan.FromSeconds(10),
        MaxResponseContentBufferSize = 1024 * 1024
    };

    internal static async Task<BuildInfo> Latest()
    {
        var head = GitHub.GetStringAsync("commits/master");
        var runs = GitHub.GetStringAsync("actions/workflows/ci.yml/runs?branch=master&event=push&per_page=1");
        await Task.WhenAll(head,runs);
        return BuildInfo.Parse(await head,await runs);
    }

    // A failed or oversized comparison counts as changed, so a needed Manager update is never skipped.
    internal static async Task<bool> ManagerChanged(string installed, string sha)
    {
        if (installed == sha) return false;
        if (!BuildInfo.ValidSha(installed) || !BuildInfo.ValidSha(sha)) return true;
        try { return ManagerChanges.Changed(await GitHub.GetStringAsync($"compare/{installed}...{sha}")); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return true; }
    }

    internal static async Task<ManagerArtifact> Artifact(BuildInfo build) =>
        ManagerArtifact.Select(build, await GitHub.GetStringAsync($"actions/runs/{build.Run}/artifacts?name=RMS-Staging-Manager"));

    internal static Stage Create(string root,string version,Action<string> report, string? source = null)
    {
        var cli=DockerPaths.Current().Cli ?? throw new InvalidDataException("Docker Desktop CLI missing.");
        return new Stage(root,version,new LocalCommands(cli,root),report) { Source = source ?? root };
    }
}
