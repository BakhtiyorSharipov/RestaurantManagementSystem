using System.Diagnostics;
using System.Security.Cryptography;
using RestaurantManagementSystem.Operations.Core;

namespace Rms.Release;

// Build only. Production signing stays in the protected publication job.
internal static class SetupBuild
{
    // Installed Managers download Setup with this limit.
    private const long Limit = 128L * 1024 * 1024;

    internal static void Run(string root, string dir)
    {
        var archive = Path.Combine(dir, ProductionKit.Archive);
        using (var file = File.OpenRead(archive))
        {
            var row = $"{Convert.ToHexStringLower(SHA256.HashData(file))}  {ProductionKit.Archive}";
            if (!File.ReadAllLines(Path.Combine(dir, ProductionKit.Checksums)).Contains(row))
                throw new InvalidDataException("Kit checksum mismatch.");
        }
        var version = ReleaseManifest.Parse(File.ReadAllText(Path.Combine(dir, ProductionKit.Manifest))).Version;
        var agentBuild = Path.Combine(dir, "agent-build");
        Publish(Path.Combine(root, "src", "RestaurantManagementSystem.Agent"), agentBuild, version);
        var agent = Path.Combine(agentBuild, "RMS-Agent.exe");
        Check(agent, version, "Agent");
        var build = Path.Combine(dir, "setup-build");
        Publish(Path.Combine(root, "src", "RestaurantManagementSystem.Manager"), build, version,
            $"-p:SetupKit={archive}", $"-p:AgentExe={agent}");
        var setup = Path.Combine(build, "RestaurantManagementSystem.Manager.exe");
        Check(setup, version, "Setup");
        if (new FileInfo(setup).Length > Limit) throw new InvalidDataException("Setup exceeds the installed Manager download limit.");
        File.Copy(setup, Path.Combine(dir, "RMS-Setup.exe"), false);
        Console.Error.WriteLine($"Packaged RMS-Setup.exe {version} with the verified Windows kit.");
    }

    private static void Check(string exe, string version, string name)
    {
        if (FileVersionInfo.GetVersionInfo(exe).FileVersion != version + ".0")
            throw new InvalidDataException($"{name} version mismatch.");
    }

    private static void Publish(string project, string output, string version, params string[] extra)
    {
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false };
        foreach (var arg in new[] { "publish", project, "-c", "Release", "-r", "win-x64", "--self-contained", "true",
            $"-p:Version={version}", "-p:PublishSingleFile=true", "-p:EnableCompressionInSingleFile=true",
            "-p:IncludeNativeLibrariesForSelfExtract=true", "-o", output }.Concat(extra))
            start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new IOException("dotnet CLI missing.");
        process.WaitForExit();
        if (process.ExitCode != 0) throw new InvalidDataException($"Publish failed for {Path.GetFileName(project)}.");
    }
}
