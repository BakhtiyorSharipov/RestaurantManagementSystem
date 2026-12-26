namespace RestaurantManagementSystem.Manager.Core;

public static class ManagerFiles
{
    // Local corruption check. Trust in the bytes comes from Setup's release signature verification.
    public static void RecordInstallation(string path, byte[] verified, byte[] helper)
    {
        var digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(verified));
        VerifyFiles(path, digest, helper);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
            stream.Write(System.Text.Encoding.ASCII.GetBytes(digest));
        File.Move(temp, path + ".sha256", true);
    }

    public static void VerifyInstallation(string path, byte[] helper) =>
        VerifyFiles(path, File.ReadAllText(path + ".sha256"), helper);

    private static void VerifyFiles(string path, string digest, byte[] helper)
    {
        var directory = Path.GetDirectoryName(path)!;
        var script = Path.Combine(directory, "maintenance.ps1");
        foreach (var item in new[] { directory, path, script })
            if (File.GetAttributes(item).HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException();
        using var input = File.OpenRead(path);
        if (Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(input)) != digest ||
            !File.ReadAllBytes(script).SequenceEqual(helper))
            throw new InvalidDataException("Manager integrity mismatch.");
    }

    public static string Validate(string root)
    {
        var folder = Path.Combine(root, "Manager");
        foreach (var item in new[] {root, folder, Path.Combine(root, ".env"), Path.Combine(root, "scripts"),
            Path.Combine(root, "scripts", "deploy.ps1"), Path.Combine(root, "docker-compose.yml"),
            Path.Combine(folder, "RMS-Manager.exe"), Path.Combine(folder, "maintenance.ps1")})
            if ((File.GetAttributes(item) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Redirected installation path.");
        if (ReleasePolicy.InstalledVersion(root) == null || File.Exists(Path.Combine(root + "-Logs", "Production", "pending-release.json")))
            throw new InvalidDataException("Incomplete installation or deployment.");
        return folder;
    }

    // The fixed executable path preserves existing desktop shortcuts and sign-in registration.
    public static void Replace(string root, byte[] executable, byte[] helper)
    {
        var folder = Validate(root);
        var exe = Path.Combine(folder, "RMS-Manager.exe");
        var script = Path.Combine(folder, "maintenance.ps1");
        if (executable.Length == 0 || helper.Length == 0) throw new InvalidDataException();
        var token = Guid.NewGuid().ToString("N");
        var next = Path.Combine(folder, token + ".new");
        var nextScript = next + ".ps1";
        try
        {
            using (var stream = new FileStream(next, FileMode.CreateNew, FileAccess.Write)) { stream.Write(executable); stream.Flush(true); }
            using (var stream = new FileStream(nextScript, FileMode.CreateNew, FileAccess.Write)) { stream.Write(helper); stream.Flush(true); }
            foreach (var backup in new[] { exe + ".previous", script + ".previous" })
                if (File.Exists(backup) && File.GetAttributes(backup).HasFlag(FileAttributes.ReparsePoint))
                    throw new InvalidDataException("Redirected backup path.");
            File.Replace(nextScript, script, script + ".previous");
            try { File.Replace(next, exe, exe + ".previous"); }
            catch
            {
                File.Replace(script + ".previous", script, null);
                throw;
            }
        }
        finally
        {
            foreach (var file in new[] { next, nextScript })
                try { File.Delete(file); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
