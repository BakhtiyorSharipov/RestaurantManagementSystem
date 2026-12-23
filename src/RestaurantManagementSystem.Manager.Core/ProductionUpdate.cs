using System.Diagnostics;
using System.Security.Cryptography;

namespace RestaurantManagementSystem.Manager.Core;

public enum UpdateOutcome { Changed, Cancelled, Failed, RolledBack, Installed }

public sealed class ProductionUpdate(ReleaseClient client)
{
    // Verify again at the point of use. A replacement release needs a new user check.
    public async Task<UpdateOutcome> RunAsync(string root, Version installed, ReleaseCheck selected,
        Func<string, Version, Version, string, string, Task<UpdateOutcome>> deploy)
    {
        if (selected.State != ReleaseState.VerifiedNewer || selected.ManifestBytes is null ||
            ReleasePolicy.InstalledVersion(root) != installed) return UpdateOutcome.Changed;

        var fresh = await client.CheckAsync(installed);
        if (fresh.State != ReleaseState.VerifiedNewer || fresh.Latest is null ||
            fresh.Latest != selected.Latest || fresh.ManifestBytes is not { } bytes ||
            !bytes.SequenceEqual(selected.ManifestBytes) || ReleasePolicy.InstalledVersion(root) != installed)
            return UpdateOutcome.Changed;

        var path = Path.Combine(Path.GetTempPath(), $"rms-{Guid.NewGuid():N}.json");
        // Deny replacement and writes throughout the PowerShell handoff.
        var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            await using (file) { await file.WriteAsync(bytes); }
            using var locked = File.OpenRead(path);
            var digest = Convert.ToHexStringLower(SHA256.HashData(bytes));
            var result = await deploy(root, installed, fresh.Latest, path, digest);
            return result == UpdateOutcome.Installed && ReleasePolicy.InstalledVersion(root) != fresh.Latest
                ? UpdateOutcome.Failed : result;
        }
        finally
        {
            File.Delete(path);
        }
    }
}

public sealed class WindowsDeployer(IProgress<string> progress)
{
    public async Task<UpdateOutcome> RunAsync(string root, Version from, Version to, string path, string digest)
    {
        var script = Path.Combine(root, "scripts", "deploy.ps1");
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,
            @"WindowsPowerShell\v1.0\powershell.exe"))
        {
            WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            ArgumentList = { "-NoProfile", "-NonInteractive", "-STA", "-ExecutionPolicy", "Bypass",
                "-File", script, "-Environment", "Production", "-Version", to.ToString(),
                "-ProductionReceipt", path, "-ManagerFrom", from.ToString(), "-ManagerDigest", digest }
        };
        // A PowerShell 7 parent can hide the Windows PowerShell 5.1 built-in modules.
        start.Environment.Remove("PSModulePath");
        progress.Report("Checking disk space, running services, database and published images…");
        using var process = Process.Start(start) ?? throw new IOException();
        // Never display raw Docker or PowerShell output, which may contain local credentials.
        var errors = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
        var outcome = UpdateOutcome.Failed;
        while (await process.StandardOutput.ReadLineAsync() is { } line)
        {
            switch (line)
            {
                case "RMS:cancelled": outcome = UpdateOutcome.Cancelled; break;
                case "RMS:rolled-back": outcome = UpdateOutcome.RolledBack; break;
                case "RMS:approval": progress.Report("Confirm the Production update in the Windows dialog."); break;
                case var s when s.StartsWith("Pulling verified "): progress.Report("Downloading signed release images…"); break;
                case var s when s.StartsWith("[1/5]"): progress.Report("1/5  Creating and validating a backup…"); break;
                case var s when s.StartsWith("[2/5]"): progress.Report("2/5  Verifying local images…"); break;
                case var s when s.StartsWith("[3/5]"): progress.Report("3/5  Applying database migrations…"); break;
                case var s when s.StartsWith("[4/5]"): progress.Report("4/5  Switching services and checking health…"); break;
                case var s when s.StartsWith("[5/5]"): progress.Report("5/5  Saving the verified version…"); break;
                default:
                    if (line == $"Production deployment verified: {to}") outcome = UpdateOutcome.Installed;
                    break;
            }
        }
        await process.WaitForExitAsync();
        await errors;
        return process.ExitCode == 0 || outcome == UpdateOutcome.RolledBack ? outcome : UpdateOutcome.Failed;
    }
}
