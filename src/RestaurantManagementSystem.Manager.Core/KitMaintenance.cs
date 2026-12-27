using System.Diagnostics;

namespace RestaurantManagementSystem.Manager.Core;

// Temporary boundary until backup and deployment are migrated. Never interrupt a write in progress.
public sealed class KitMaintenance(string root, ProductionRecords records)
{
    public async Task BackupAsync()
    {
        var lines = await RunKitAsync("backup.ps1", "-Environment", "Production");
        var location = lines.Single(x => x.StartsWith("Location: ", StringComparison.Ordinal))[10..];
        var policy = Path.Combine(root, "scripts", "backup-policy.ps1");
        ProductionRecords.Regular(policy);
        records.RecordManual(location, File.ReadLines(policy).Any(s => s.StartsWith("function Read-PortableBackup(")));
    }

    public async Task<bool> RollbackAsync(Version version, string previous)
    {
        if (records.Rollback(version).Previous.ToString() != previous || ReleasePolicy.InstalledVersion(root) != version)
            throw new InvalidDataException();
        var output = await RunKitAsync("deploy.ps1", "-Environment", "Production", "-Version", previous,
            "-ManualRollback", "-UseExistingImages", "-ManagerRollbackFrom", version.ToString(), "-PassThru");
        if (output.Contains("RMS:cancelled")) return false;
        if (ReleasePolicy.InstalledVersion(root)?.ToString() != previous) throw new InvalidDataException();
        return true;
    }

    // Only the original backup and deployment entry points remain in this maintenance path.
    private async Task<string[]> RunKitAsync(string script, params string[] arguments)
    {
        var folder = Path.Combine(root, "scripts");
        var file = Path.Combine(folder, script);
        ProductionRecords.Regular(folder);
        ProductionRecords.Regular(file);
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"))
        {
            WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            ArgumentList = { "-NoProfile", "-NonInteractive", "-STA", "-ExecutionPolicy", "Bypass", "-File", file }
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        start.Environment.Remove("PSModulePath");
        start.Environment.Remove("DOCKER_HOST");
        start.Environment["DOCKER_CONTEXT"] = "desktop-linux";
        if (DockerPaths.Current().Cli is { } cli)
            start.Environment["PATH"] = Path.GetDirectoryName(cli) + Path.PathSeparator + start.Environment["PATH"];
        using var process = Process.Start(start) ?? throw new IOException();
        var errors = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
        var output = process.StandardOutput.ReadToEndAsync();
        await Task.WhenAll(errors, output, process.WaitForExitAsync());
        if (process.ExitCode != 0) throw new IOException();
        return (await output).ReplaceLineEndings("\n").Split('\n');
    }
}
