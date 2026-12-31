namespace RestaurantManagementSystem.Manager.Core;

public static class DockerPaths
{
    public static (string? Desktop, string? Cli) Resolve(string programFiles, string localAppData, Func<string,bool> exists)
    {
        var folders = new[] { Path.Combine(programFiles, "Docker", "Docker"),
            Path.Combine(localAppData, "Programs", "DockerDesktop") }.Where(Path.IsPathFullyQualified).ToArray();
        return (folders.Select(p => Path.Combine(p, "Docker Desktop.exe")).FirstOrDefault(exists),
            folders.Select(p => Path.Combine(p, "resources", "bin", "docker.exe")).FirstOrDefault(exists));
    }

    public static (string? Desktop, string? Cli) Current() =>
        Resolve(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), File.Exists);

    public static void PrepareProcess()
    {
        // Docker finds its credential helpers on PATH. Only this process and its children inherit the fallback.
        var cli = Current().Cli;
        if (cli == null) return;
        var folder = Path.GetDirectoryName(cli)!;
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        if (!path.Split(Path.PathSeparator).Contains(folder, StringComparer.OrdinalIgnoreCase))
            Environment.SetEnvironmentVariable("PATH", path + Path.PathSeparator + folder);
    }
}
