using System.Diagnostics;

namespace Rms.Staging;

internal static class DeploymentCheckout
{
    // A clone of GitHub master beside the published Manager, so the developer projects folder stays clean.
    internal static string Location() => Path.Combine(Path.GetDirectoryName(Environment.ProcessPath)!, "checkout");

    // Released handles remove the file, so no lock files are left beside the checkout or Manager.
    internal static FileStream Lease(string path) =>
        new(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);

    private static string GitPath()
    {
        var git = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Git", "cmd", "git.exe");
        return File.Exists(git) ? git : throw new InvalidDataException("Install Git for Windows in Program Files.");
    }

    internal static string Head(string path)
    {
        var head = Exec(GitPath(), path, "rev-parse", "HEAD");
        return BuildInfo.ValidSha(head) ? head : throw new InvalidDataException("Check the deployed checkout.");
    }

    internal static string Prepare(BuildInfo build) =>
        Sync(GitPath(), Location(), $"https://github.com/{BuildInfo.Repo}.git", build);

    // Only the fixture harness supplies a local remote. Never switch or reset the developer checkout.
    internal static string Sync(string git, string path, string remote, BuildInfo build)
    {
        if (!build.Ready || !BuildInfo.ValidSha(build.Sha)) throw new InvalidDataException("Wait for successful master CI.");
        var parent = Path.GetDirectoryName(path)!;
        for (var dir = new DirectoryInfo(parent); dir != null; dir = dir.Parent)
            if (dir.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException("Redirected checkout.");
        using var lease = Lease(path + ".lock");
        string Run(string cwd, params string[] args) => Exec(git, cwd, args);
        string Git(params string[] args) => Run(path, args);
        if (!Directory.Exists(path))
        {
            var temp = path + "." + Guid.NewGuid().ToString("N");
            Run(parent, "clone", "--no-tags", "--single-branch", "--branch", "master", "--", remote, temp);
            Directory.Move(temp, path);
        }
        foreach (var item in new[] { path, Path.Combine(path, ".git"), Path.Combine(path, ".git", "config") })
            if (File.GetAttributes(item).HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("Redirected checkout.");
        OperationsPolicy.CheckRoot(path);
        if (Git("remote", "get-url", "--all", "origin") != remote ||
            Git("status", "--porcelain", "--ignored").Length != 0)
            throw new InvalidDataException("Dedicated checkout changed. Inspect its origin and local files.");
        if (Git("rev-parse", "HEAD") != build.Sha)
        {
            Git("fetch", "--no-tags", "--no-recurse-submodules", remote, "refs/heads/master");
            if (Git("rev-parse", "FETCH_HEAD") != build.Sha)
                throw new InvalidDataException("Master changed during sync. Wait for the next poll.");
            Git("merge", "--ff-only", build.Sha);
        }
        if (Git("rev-parse", "HEAD") != build.Sha || Git("status", "--porcelain", "--ignored").Length != 0)
            throw new InvalidDataException("Dedicated checkout does not match successful CI.");
        OperationsPolicy.VerifiedHash(path, "docker-compose.staging.yml");
        return path;
    }

    private static string Exec(string git, string cwd, params string[] args)
    {
        var start = new ProcessStartInfo(git)
        {
            WorkingDirectory = cwd, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var key in start.Environment.Keys.Where(k => k.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)).ToArray())
            start.Environment.Remove(key);
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        start.Environment["GIT_CONFIG_GLOBAL"] = OperatingSystem.IsWindows() ? "NUL" : "/dev/null";
        foreach (var arg in new[] { "-c", "core.hooksPath=/dev/null", "-c", "core.fsmonitor=false",
            "-c", "submodule.recurse=false", "-c", "core.autocrlf=false" }.Concat(args))
            start.ArgumentList.Add(arg);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(90000))
        {
            process.Kill(true);
            throw new TimeoutException("Git timed out.");
        }
        Task.WaitAll(output, errors);
        if (process.ExitCode != 0)
            throw new InvalidDataException("Git sync failed. Check connectivity, disk space and the dedicated checkout.");
        return output.Result.Trim();
    }
}
