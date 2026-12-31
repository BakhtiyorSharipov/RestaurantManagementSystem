using System.Security.Cryptography;
using System.Text;

namespace RestaurantManagementSystem.Manager.Core;

public static class ManagerFiles
{
    private static void Regular(string path, bool optional = false)
    {
        try
        {
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("Redirected installation path.");
        }
        catch (FileNotFoundException) when (optional) { }
        catch (DirectoryNotFoundException) when (optional) { }
    }

    // Local corruption check only. Setup establishes trust by verifying the release and executable.
    public static void VerifyInstallation(string path)
    {
        var marker = path + ".sha256";
        Regular(Path.GetDirectoryName(path)!);
        Regular(path);
        Regular(marker);
        if (new FileInfo(marker).Length != 64) throw new InvalidDataException();
        VerifyBytes(path, File.ReadAllText(marker));
    }

    private static void VerifyBytes(string path, string digest)
    {
        using var input = File.OpenRead(path);
        if (Convert.ToHexString(SHA256.HashData(input)) != digest)
            throw new InvalidDataException("Manager integrity mismatch.");
    }

    public static void RecordInstallation(string path, byte[] verified)
    {
        var digest = Convert.ToHexString(SHA256.HashData(verified));
        Regular(Path.GetDirectoryName(path)!);
        Regular(path);
        Regular(path + ".sha256", true);
        VerifyBytes(path, digest);
        var marker = path + ".sha256";
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var original = temp + ".old";
        var exists = File.Exists(marker);
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
            {
                stream.Write(Encoding.ASCII.GetBytes(digest));
                stream.Flush(true);
            }
            if (exists) File.Replace(temp, marker, original);
            else File.Move(temp, marker);
            try { VerifyInstallation(path); }
            catch
            {
                if (exists) File.Replace(original, marker, null);
                else File.Delete(marker);
                throw;
            }
            if (exists) Discard(original);
        }
        finally { Discard(temp); }
    }

    private static void Discard(string temporary)
    {
        try { File.Delete(temporary); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public static string Validate(string root, bool repair = false)
    {
        var folder = Path.Combine(root, "Manager");
        var exe = Path.Combine(folder, "RMS-Manager.exe");
        foreach (var item in new[] { root, Path.Combine(root, ".env"), Path.Combine(root, "scripts"),
            Path.Combine(root, "docker-compose.yml") })
            Regular(item);
        var marker = Path.Combine(root, "scripts", "kit-format.txt");
        if (!File.Exists(marker)) throw new InvalidDataException(RestaurantManagementSystem.Operations.Core.RestaurantSchedule.Unsupported);
        Regular(marker);
        Regular(Path.Combine(root, "scripts", "restaurant-release.json"));
        if (File.ReadAllText(marker) != "native-v2") throw new InvalidDataException("Unsupported restaurant kit.");
        Regular(folder, repair);
        Regular(exe, repair);
        Regular(exe + ".sha256", true);
        Regular(exe + ".previous", true);
        var logs = Path.Combine(root + "-Logs", "Production");
        Regular(root + "-Logs", true);
        Regular(logs, true);
        if (ReleasePolicy.InstalledVersion(root) == null) throw new InvalidDataException("Incomplete installation.");
        try
        {
            File.GetAttributes(Path.Combine(logs, "pending-release.json"));
            throw new InvalidDataException("Pending deployment.");
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
        return folder;
    }

    // Preserve the fixed path used by existing shortcuts and sign-in registrations.
    public static void Replace(string root, byte[] executable)
    {
        if (executable.Length == 0) throw new InvalidDataException();
        var folder = Validate(root, repair: true);
        Directory.CreateDirectory(folder);
        Regular(folder);
        ReplaceOne(Path.Combine(folder, "RMS-Manager.exe"), executable);
    }

    public static void InstallPair(string root, byte[] manager, byte[] agent, bool fresh = false)
    {
        var folder = Validate(root, repair: true);
        Directory.CreateDirectory(folder);
        Regular(folder);
        var exe = Path.Combine(folder, "RMS-Manager.exe");
        var worker = Path.Combine(folder, "RMS-Agent.exe");
        foreach (var file in new[] { worker, worker + ".sha256", worker + ".previous" })
            Regular(file, true);
        if (fresh && new[] { exe, worker, exe + ".sha256", worker + ".sha256" }.Any(Path.Exists))
            throw new InvalidDataException("Existing installation.");
        if (agent.Length == 0 || manager.Length == 0) throw new InvalidDataException();
        var existed = File.Exists(worker);
        var marker = worker + ".sha256";
        var saved = marker + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var hadMarker = File.Exists(marker);
        if (hadMarker) File.Copy(marker, saved);
        try { ReplaceOne(worker, agent); }
        catch { Discard(saved); throw; }
        try { ReplaceOne(exe, manager); }
        catch
        {
            if (existed) File.Replace(worker + ".previous", worker, null);
            else File.Delete(worker);
            if (hadMarker) File.Move(saved, marker, true);
            else File.Delete(marker);
            throw;
        }
        Discard(saved);
    }

    private static void ReplaceOne(string exe, byte[] executable)
    {
        var folder = Path.GetDirectoryName(exe)!;
        var next = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".new");
        var exists = File.Exists(exe);
        try
        {
            using (var stream = new FileStream(next, FileMode.CreateNew, FileAccess.Write))
            {
                stream.Write(executable);
                stream.Flush(true);
            }
            VerifyBytes(next, Convert.ToHexString(SHA256.HashData(executable)));
            if (exists) File.Replace(next, exe, exe + ".previous");
            else File.Move(next, exe);
            try { RecordInstallation(exe, executable); }
            catch
            {
                if (exists) File.Replace(exe + ".previous", exe, null);
                else File.Delete(exe);
                throw;
            }
        }
        finally { Discard(next); }
    }
}