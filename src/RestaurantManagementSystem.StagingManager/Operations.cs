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

    internal static Stage Create(string root,string version,Action<string> report)
    {
        var cli=DockerPaths.Current().Cli ?? throw new InvalidDataException("Docker Desktop CLI missing.");
        return new Stage(root,version,new LocalCommands(cli,root),report);
    }
}
