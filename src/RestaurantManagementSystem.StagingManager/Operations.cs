using System.Diagnostics;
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

    internal static async Task Run(string root, string current, string? rollback, bool apply, IProgress<string> progress)
    {
        OperationsPolicy.CheckScripts(root);
        var record = Records.Read(current);
        if (!OperationsPolicy.Version(current) || Dashboard.Version(root) != current ||
            record.Pending || (rollback != null && rollback != record.Previous))
            throw new InvalidDataException("Staging state changed or pending. Refresh and check the history.");
        var args = OperationsPolicy.Arguments(rollback,apply);
        await Shell(root,args,line =>
        {
            if (OperationsPolicy.Progress(line) is string safe) progress.Report(safe);
        });
        if (!apply) return;
        var version = Dashboard.Version(root);
        var after = Records.Read(version);
        if (version == current && rollback == null && !after.Pending)
        {
            progress.Report("No version change. Check CI and any rejected commit in history.");
            return;
        }
        if (!OperationsPolicy.Version(version) || after.Pending ||
            (rollback == null ? after.Commit == null : version != rollback ||
             !File.Exists(Path.Combine(Records.Logs,$"rollback-{current}.json"))))
            throw new InvalidDataException("No verified completion record. Inspect Staging before retrying.");
        progress.Report($"Verified Staging {current} → {version}");
    }

    internal static async Task Shell(string root, string[] args, Action<string> receive)
    {
        var cli = DockerPaths.Current().Cli ?? throw new InvalidDataException("Docker Desktop CLI missing.");
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"))
        {
            WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true
        };
        foreach (var key in start.Environment.Keys.Where(k => k.StartsWith("COMPOSE_",StringComparison.OrdinalIgnoreCase)
            || k is "DOCKER_CONTEXT" or "DOCKER_HOST" or "DOCKER_TLS_VERIFY" or "DOCKER_CERT_PATH").ToArray())
            start.Environment.Remove(key);
        MaintenancePolicy.ConfigureModules(start);
        start.Environment["DOCKER_CONTEXT"] = "desktop-linux";
        start.Environment["PATH"] = Path.GetDirectoryName(cli) + ";" + start.Environment["PATH"];
        foreach (var arg in new[]{"-NoProfile","-NonInteractive","-ExecutionPolicy","Bypass","-File",
            Path.Combine(root,"scripts",args[0])}.Concat(args.Skip(1))) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new InvalidOperationException();
        process.StandardInput.Close();
        async Task Pump(StreamReader reader)
        {
            while (await reader.ReadLineAsync() is string line)
                receive(line);
        }
        // Drain both pipes concurrently. Never terminate a migration or switch on a UI timeout.
        await Task.WhenAll(Pump(process.StandardOutput),Pump(process.StandardError),process.WaitForExitAsync());
        if (process.ExitCode != 0)
            throw new InvalidDataException($"PowerShell exited with code {process.ExitCode}. Check Docker, release evidence and Staging logs.");
    }
}
