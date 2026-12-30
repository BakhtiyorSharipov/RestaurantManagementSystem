using RestaurantManagementSystem.Operations.Core;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using RestaurantManagementSystem.Manager.Core;

namespace Rms.Staging;

internal static class Operations
{
    private static HttpClient Client() => new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        BaseAddress = new Uri($"https://api.github.com/repos/{BuildInfo.Repo}/"),
        DefaultRequestHeaders = { { "User-Agent","RMS-Staging-Manager" } },
        Timeout = TimeSpan.FromSeconds(10),
        MaxResponseContentBufferSize = 1024 * 1024
    };

    private static readonly HttpClient Anonymous = Client();

    // Signed requests get 5,000 GitHub API calls an hour instead of 60 shared by the whole network.
    // The token is held in memory and sent only to api.github.com, with redirects disabled.
    private static readonly Lazy<HttpClient?> Signed = new(() =>
    {
        if (CliToken() is not string token) return null;
        var client = Client();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return client;
    });

    private static string? CliToken()
    {
        var gh = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "GitHub CLI", "gh.exe");
        if (!File.Exists(gh)) return null;
        try
        {
            var info = new ProcessStartInfo(gh)
            {
                UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
                ArgumentList = { "auth", "token", "--hostname", "github.com" }
            };
            info.Environment["GH_PROMPT_DISABLED"] = "1";
            using var cli = Process.Start(info)!;
            var output = cli.StandardOutput.ReadToEndAsync();
            var errors = cli.StandardError.ReadToEndAsync();
            if (!cli.WaitForExit(10000))
            {
                cli.Kill(true);
                return null;
            }
            Task.WaitAll(output, errors);
            return cli.ExitCode == 0 ? OperationsPolicy.GitHubToken(output.Result) : null;
        }
        catch (Exception e) when (e is IOException or System.ComponentModel.Win32Exception or InvalidOperationException) { return null; }
    }

    // A missing or rejected GitHub CLI sign-in falls back to anonymous requests.
    private static async Task<string> Get(string path)
    {
        if (Signed.Value is HttpClient signed)
        {
            using var response = await signed.GetAsync(path);
            if (response.StatusCode != HttpStatusCode.Unauthorized)
            {
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadAsStringAsync();
            }
        }
        return await Anonymous.GetStringAsync(path);
    }

    internal static async Task<BuildInfo> Latest()
    {
        var head = Get("commits/master");
        var runs = Get("actions/workflows/ci.yml/runs?branch=master&event=push&per_page=1");
        await Task.WhenAll(head,runs);
        return BuildInfo.Parse(await head,await runs);
    }

    // A failed or oversized comparison counts as changed, so a needed Manager update is never skipped.
    internal static async Task<bool> ManagerChanged(string installed, string sha)
    {
        if (installed == sha) return false;
        if (!BuildInfo.ValidSha(installed) || !BuildInfo.ValidSha(sha)) return true;
        try { return ManagerChanges.Changed(await Get($"compare/{installed}...{sha}")); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return true; }
    }

    internal static async Task<ManagerArtifact> Artifact(BuildInfo build) =>
        ManagerArtifact.Select(build, await Get($"actions/runs/{build.Run}/artifacts?name=RMS-Staging-Manager"));

    internal static Stage Create(string root,string version,Action<string> report, string? source = null)
    {
        var cli=DockerPaths.Current().Cli ?? throw new InvalidDataException("Docker Desktop CLI missing.");
        return new Stage(root,version,new LocalCommands(cli,root),report) { Source = source ?? root };
    }
}
