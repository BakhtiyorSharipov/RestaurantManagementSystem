using System.Diagnostics;
using System.Text.Json;
using RestaurantManagementSystem.Operations.Core;

namespace Rms.Release;

// CI release tooling. Builds and verifies artifacts only. It never connects to a restaurant.
// Diagnostics go to stderr. Only requested values are written to stdout.
internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            var options = Options(args.Skip(1).ToArray());
            switch (args.FirstOrDefault())
            {
                case "production":
                    Console.WriteLine(Production(options));
                    return 0;
                case "export-kit":
                    var manifest = ReleaseManifest.Parse(File.ReadAllText(options["manifest"]));
                    ProductionKit.Export(Full(options["root"]), Full(options["out"]), manifest);
                    Console.WriteLine(manifest.Version);
                    return 0;
                case "build-setup":
                    SetupBuild.Run(Full(options["root"]), Full(options["dir"]));
                    return 0;
                default:
                    Console.Error.WriteLine("""
                        Usage:
                          rms-release production --event FILE --tags FILE --repo OWNER/NAME --root DIR --out DIR
                          rms-release export-kit --manifest FILE --root DIR --out DIR
                          rms-release build-setup --root DIR --dir DIR
                        """);
                    return 2;
            }
        }
        catch (Exception e) when (e is InvalidDataException or IOException or KeyNotFoundException or JsonException)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
    }

    private static string Full(string path) => Path.GetFullPath(path);

    private static Dictionary<string, string> Options(string[] args)
    {
        if (args.Length % 2 != 0) throw new InvalidDataException("Expected --name value pairs.");
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < args.Length; i += 2)
            if (!args[i].StartsWith("--", StringComparison.Ordinal) || !options.TryAdd(args[i][2..], args[i + 1]))
                throw new InvalidDataException($"Unexpected option {args[i]}.");
        return options;
    }

    // Approve the PR's RMS-STAGING line, prove both digests against the registry and package the kit.
    private static string Production(Dictionary<string, string> options)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(options["event"]));
        var root = Full(options["root"]);
        var tags = File.ReadAllLines(options["tags"]).Where(t => t.Length > 0);
        var manifest = ReleasePromotion.Manifest(doc.RootElement.GetProperty("pull_request"), options["repo"],
            ReleasePromotion.Migrations(root), tags);
        foreach (var service in new[] { "api", "client" })
        {
            var reference = manifest.Reference(service);
            var (image, digest) = (reference.Split('@')[0], reference.Split('@')[1]);
            if (ReleasePromotion.RegistryDigest(Docker("buildx", "imagetools", "inspect", $"{image}:sha-{manifest.Commit}")) != digest)
                throw new InvalidDataException($"{service} registry digest differs from Staging.");
            using var metadata = JsonDocument.Parse(Docker("buildx", "imagetools", "inspect", reference, "--format", "{{json .Image}}"));
            ReleasePromotion.AssertImage(metadata.RootElement, service, manifest.Commit);
            Console.Error.WriteLine(reference);
        }
        ProductionKit.Export(root, Full(options["out"]), manifest);
        Console.Error.WriteLine($"Verified v{manifest.Version} from {manifest.Commit}. No restaurant was updated.");
        return manifest.Version;
    }

    private static string Docker(params string[] args)
    {
        var start = new ProcessStartInfo("docker") { RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new IOException("Docker CLI missing.");
        var output = process.StandardOutput.ReadToEndAsync();
        if (!process.WaitForExit(TimeSpan.FromMinutes(2)))
        {
            process.Kill(true);
            throw new IOException("Docker timed out.");
        }
        if (process.ExitCode != 0) throw new InvalidDataException($"docker {args[0]} {args[1]} failed.");
        return output.GetAwaiter().GetResult();
    }
}
