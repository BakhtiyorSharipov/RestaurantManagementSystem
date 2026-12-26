using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Sigstore;

namespace RestaurantManagementSystem.Manager.Core;

public enum ReleaseState { VerifiedNewer, Current, Older, NoInstallation, Unsigned, Invalid, Offline, Unavailable, RateLimited }

public sealed record ReleaseCheck(ReleaseState State, Version? Latest = null, string? Commit = null)
{
    internal byte[]? ManifestBytes { get; init; }
    internal string? KitDigest { get; init; }
    internal string? ManagerDigest { get; init; }
    internal string? ManagerBundleDigest { get; init; }

    public void VerifySetupKit(byte[] archive, byte[] manifest)
    {
        if (State != ReleaseState.NoInstallation || KitDigest is null || ManifestBytes is null ||
            !ManifestBytes.SequenceEqual(manifest))
            throw new InvalidDataException("Setup does not match the signed Production release.");
        ReleasePolicy.MatchDigest(archive, KitDigest);
    }
}

public interface ISignatureVerifier
{
    Task VerifyAsync(byte[] checksums, byte[] signature, CancellationToken cancellationToken);
}

public sealed class ProductionSignature : ISignatureVerifier
{
    public const string Identity = "https://github.com/" + ReleasePolicy.Repository +
        "/.github/workflows/production.yml@refs/heads/production";

    public async Task VerifyAsync(byte[] checksums, byte[] signature, CancellationToken cancellationToken)
    {
        using var input = new MemoryStream(signature, writable: false);
        var bundle = SigstoreBundle.Deserialize(input);
        if (bundle.MessageSignature is null) throw new InvalidDataException("Expected a signed blob.");
        var policy = new VerificationPolicy
        {
            CertificateIdentity = new CertificateIdentity
            {
                Issuer = "https://token.actions.githubusercontent.com",
                SubjectAlternativeName = Identity
            },
            RequireTransparencyLog = true
        };
        using var artifact = new MemoryStream(checksums, writable: false);
        await new SigstoreVerifier().VerifyStreamAsync(artifact, bundle, policy, cancellationToken);
    }
}

public static class ReleasePolicy
{
    public const string Repository = "BakhtiyorSharipov/RestaurantManagementSystem";
    public const string SignatureName = "checksums.sigstore.json";
    public const string ManagerExe = "RMS-Setup.exe";
    public const string ManagerBundle = "RMS-Setup.exe.sigstore.json";
    public const string Archive = "RMS-Windows.zip";
    public const string Manifest = "release.json";
    public const string Checksums = "checksums.txt";
    private static readonly JsonDocumentOptions Options = new() { AllowDuplicateProperties = false, MaxDepth = 24 };

    public static Version? ParseVersion(string? value) =>
        value is { Length: <= 29 } && Regex.IsMatch(value, @"\A(?:0|[1-9][0-9]{0,8})(?:\.(?:0|[1-9][0-9]{0,8})){2}\z")
            ? Version.Parse(value) : null;

    public static Version? InstalledVersion(string folder)
    {
        var file = Path.Combine(folder, ".env");
        if (!File.Exists(file)) return null;
        var lines = File.ReadLines(file).Where(x => x.StartsWith("RMS_VERSION=", StringComparison.Ordinal)).Take(2).ToArray();
        return lines.Length == 1 ? ParseVersion(lines[0][12..].Trim()) : null;
    }

    internal static (Version Version, Dictionary<string,string> Digests) ReadListing(byte[] json)
    {
        using var doc = JsonDocument.Parse(json, Options);
        var root = doc.RootElement;
        var tag = root.GetProperty("tag_name").GetString();
        if (root.GetProperty("draft").GetBoolean() || root.GetProperty("prerelease").GetBoolean()
            || tag is not ['v', ..] || ParseVersion(tag[1..]) is not { } version)
            throw new InvalidDataException("Expected a stable release.");
        var digests = new Dictionary<string,string>(StringComparer.Ordinal);
        foreach (var asset in root.GetProperty("assets").EnumerateArray())
        {
            var name = asset.GetProperty("name").GetString();
            if (name is not (Manifest or Archive or Checksums or SignatureName or ManagerExe or ManagerBundle)) continue;
            var digest = asset.GetProperty("digest").GetString() ?? "";
            if (asset.GetProperty("state").GetString() != "uploaded" ||
                !Regex.IsMatch(digest, @"\Asha256:[a-f0-9]{64}\z") || !digests.TryAdd(name, digest[7..]))
                throw new InvalidDataException("Invalid release asset.");
        }
        if (!digests.ContainsKey(Manifest) || !digests.ContainsKey(Archive) || !digests.ContainsKey(Checksums))
            throw new InvalidDataException("Incomplete release.");
        return (version, digests);
    }

    internal static void MatchDigest(byte[] bytes, string expected)
    {
        if (Convert.ToHexStringLower(SHA256.HashData(bytes)) != expected)
            throw new InvalidDataException("Release file differs from published digest.");
    }

    internal static string Validate(byte[] manifest, byte[] sums, Version version, Dictionary<string,string> digests)
    {
        var rows = Encoding.ASCII.GetString(sums).Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
        if (rows.Length != 2 || !rows.Contains($"{digests[Manifest]}  {Manifest}") ||
            !rows.Contains($"{digests[Archive]}  {Archive}"))
            throw new InvalidDataException("Signed checksums do not match the release.");
        MatchDigest(manifest, digests[Manifest]);
        using var doc = JsonDocument.Parse(manifest, Options);
        var root = doc.RootElement;
        var commit = root.GetProperty("commit").GetString() ?? "";
        if (root.GetProperty("version").GetString() != version.ToString() ||
            !Regex.IsMatch(commit, @"\A[a-f0-9]{40}\z")) throw new InvalidDataException("Invalid release identity.");
        var refs = root.GetProperty("references");
        foreach (var service in new[] { "api", "client" })
        {
            var image = refs.GetProperty(service).GetString() ?? "";
            if (!Regex.IsMatch(image, $@"\Aghcr\.io/bakhtiyorsharipov/rms-{service}@sha256:[a-f0-9]{{64}}\z"))
                throw new InvalidDataException("Unexpected image reference.");
        }
        var migrations = root.GetProperty("migrations").EnumerateArray().Select(x => x.GetString() ?? "").ToArray();
        if (migrations.Length == 0 || migrations.Distinct().Count() != migrations.Length ||
            migrations.Any(x => !Regex.IsMatch(x, @"\A[0-9]{14}_[A-Za-z0-9_]+\z")))
            throw new InvalidDataException("Invalid migration list.");
        return commit;
    }
}
