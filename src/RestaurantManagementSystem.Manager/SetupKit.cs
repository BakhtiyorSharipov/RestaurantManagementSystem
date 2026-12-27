using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using RestaurantManagementSystem.Manager.Core;

namespace RestaurantManagementSystem.Manager;

internal sealed class SetupProblem(string message) : Exception(message);

internal sealed class SetupKit : IDisposable
{
    private readonly DirectoryInfo _workspace;

    internal static byte[] Resource(string name)
    {
        using var stream = typeof(SetupKit).Assembly.GetManifestResourceStream(name) ?? throw new InvalidDataException();
        using var result = new MemoryStream();
        stream.CopyTo(result);
        return result.ToArray();
    }

    internal static void CheckPackage()
    {
        using var kit = new ZipArchive(new MemoryStream(Resource(ReleasePolicy.Archive), writable: false));
        _ = AgentBytes();
        var files = kit.Entries.Select(e => e.FullName.Replace('\\', '/')).ToHashSet(StringComparer.Ordinal);
        if (!files.Contains("scripts/install-restaurant.ps1") || !files.Contains("scripts/restaurant-release.json") ||
            !files.Contains("docker-compose.yml") || typeof(SetupKit).Assembly.GetManifestResourceInfo("maintenance.ps1") != null)
            throw new InvalidDataException();
        using var manifest = kit.Entries.Single(e => e.FullName.Replace('\\', '/') == "scripts/restaurant-release.json").Open();
        using var doc = System.Text.Json.JsonDocument.Parse(manifest);
        if (doc.RootElement.GetProperty("version").GetString() != ManagerUpgrade.VersionNumber.ToString())
            throw new InvalidDataException("Manager build version differs from the embedded release.");
    }

    internal static byte[] VerifyPackage(ReleaseCheck release)
    {
        var bytes = Resource(ReleasePolicy.Archive);
        using var kit = new ZipArchive(new MemoryStream(bytes, writable: false));
        var manifest = kit.Entries.Single(e => e.FullName.Replace('\\', '/') == "scripts/restaurant-release.json");
        using var content = new MemoryStream();
        using (var input = manifest.Open()) input.CopyTo(content);
        try { release.VerifySetupKit(bytes, content.ToArray()); }
        catch (InvalidDataException) { throw new SetupProblem("This installer does not match the latest signed release. Download the newest RMS-Setup.exe."); }

        return bytes;
    }

    public SetupKit(ReleaseCheck release)
    {
        var bytes = VerifyPackage(release);
        using var kit = new ZipArchive(new MemoryStream(bytes, writable: false));
        _workspace = Directory.CreateTempSubdirectory("RMS-Setup-");
        try { kit.ExtractToDirectory(_workspace.FullName, overwriteFiles: false); }
        catch { Dispose(); throw; }
    }

    public async Task RunAsync(string root, string? password, bool nightly, bool images, IProgress<string> progress, bool? remove = null, string? restore = null, string? receipt = null, bool applyRestore = false, string? schedulePin = null)
    {
        if (root is not (@"C:\RMS" or @"D:\RMS")) throw new InvalidDataException();
        var script = Path.Combine(_workspace.FullName, "scripts", "install-restaurant.ps1");
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = _workspace.FullName,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            ArgumentList = { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script,
                "-Wizard", "-DriveLetter", root[..1], password == null && remove == null && !applyRestore ? "-WhatIf" : "-Apply" }
        };
        info.Environment.Remove("PSModulePath");
        var action = remove == true ? "Remove" : "Resume";
        if (remove != null) { info.ArgumentList.Add("-Recovery"); info.ArgumentList.Add(action); }
        if (restore != null)
        {
            info.ArgumentList.Add("-RestoreFolder");
            info.ArgumentList.Add(restore);
            info.ArgumentList.Add("-ReceiptHash");
            info.ArgumentList.Add(receipt ?? throw new InvalidDataException());
        }
        info.ArgumentList.Add("-NativeTasks");
        if (schedulePin != null)
        {
            info.ArgumentList.Add("-SchedulePin");
            info.ArgumentList.Add(schedulePin);
        }
        if (!nightly) info.ArgumentList.Add("-SkipNightly");
        if (!images) info.ArgumentList.Add("-SkipImages");
        var stage = "Checking Docker, local resources and registry access";
        progress.Report(stage + "…");
        using var process = Process.Start(info) ?? throw new SetupProblem("Windows PowerShell 5.1 is required.");
        var errors = process.StandardError.ReadToEndAsync();
        if (password != null) await process.StandardInput.WriteLineAsync(password);
        if (remove != null) await process.StandardInput.WriteLineAsync($"{action} {root}");
        if (applyRestore) await process.StandardInput.WriteLineAsync($"Restore {receipt}");
        process.StandardInput.Close();
        bool verified = false;
        while (await process.StandardOutput.ReadLineAsync() is { } line)
        {
            if (remove != null && line == "RMS-RECOVERY-OK") verified = true;
            if (remove == null && password == null && !applyRestore && line.StartsWith("Fresh Production ", StringComparison.Ordinal)) verified = true;
            if ((password != null || applyRestore) && line.StartsWith("Installation verified.", StringComparison.Ordinal)) verified = true;
            string? next = line switch
            {
                "RMS-CHECK:retry-1" => "Docker download interrupted. Retrying in 5 seconds (2 of 3)",
                "RMS-CHECK:retry-2" => "Docker download interrupted. Retrying in 10 seconds (3 of 3)",
                "RMS-CHECK:source" => "Checking Production receipt and backup integrity",
                "RMS-CHECK:restore" => "Restoring uploads, database and checking schema compatibility",
                "RMS-CHECK:local" => "Checking Windows, drives, existing installation and port 8080",
                "RMS-CHECK:cli" => "Finding docker.exe for this Windows account",
                "RMS-CHECK:context" => "Checking the local Docker Desktop context",
                "RMS-CHECK:engine" => "Checking Docker Engine and Linux x64 containers",
                "RMS-CHECK:compose" => "Checking Docker Compose 2.20 or newer",
                "RMS-CHECK:buildx" => "Checking Docker Buildx",
                "RMS-CHECK:inventory" => "Checking existing restaurant containers, volumes and images",
                "RMS-CHECK:manifest" => "Checking the Production release manifest",
                "RMS-CHECK:registry-api" => "Verifying API image metadata at ghcr.io",
                "RMS-CHECK:registry-client" => "Verifying frontend image metadata at ghcr.io",
                "RMS-CHECK:folders" => "Creating protected restaurant folders and configuration",
                _ when line.StartsWith("Downloading api ") => "Downloading the verified API image",
                _ when line.StartsWith("Downloading client ") => "Downloading the frontend and database dependencies",
                _ when line.StartsWith("Starting new PostgreSQL") => "Creating the database and applying migrations",
                "Creating restaurant owner." => "Creating the Admin account",
                "Starting API and frontend." => "Starting the API and frontend",
                "Verifying restaurant owner and services." => "Verifying the Admin role and service health",
                "Checking installation ownership." => "Checking local Docker ownership, task paths and running versions",
                "Removing restaurant resources." => "Removing RMS resources after backup. If interrupted, inspect the archive before retrying",
                "Checking image retention." => "Checking Docker image retention",
                "Creating initial backup." => "Creating and validating the initial backup",
                "Registering selected maintenance tasks." => "Configuring maintenance",
                _ => null
            };
            if (next != null)
            {
                if (!line.StartsWith("RMS-CHECK:retry-", StringComparison.Ordinal)) stage = next;
                progress.Report(next + "…");
            }
        }
        await process.WaitForExitAsync();
        var error = await errors;
        if (process.ExitCode == 0 && verified) return;
        // Report only fixed guidance. PowerShell exception details can contain private configuration.
        var problem = error switch
        {
            _ when error.Contains("Docker probe timed out") => "Docker did not respond after three attempts. Wait for Engine running and use Resume.",
            _ when error.Contains("Docker engine unavailable") => "Docker readiness failed after three attempts. Check the local context and backup log.",
            _ when stage.StartsWith("Checking Production receipt") => "Select an intact, trusted Production backup with its original folder name.",
            _ when stage.StartsWith("Restoring uploads") => "Preserve the source and partial installation. Check the archive and release compatibility before retrying.",
            _ when error.Contains("LAN rule") => "Remove the RMS firewall rule under Connect devices before deleting.",
            _ when error.Contains("Existing") => "Existing RMS files, resources or tasks detected. Setup will not replace them.",
            _ when error.Contains("8080") => "Port 8080 is already in use.",
            _ when error.Contains("Compose variable") => "Remove conflicting Compose environment overrides.",
            _ when error.Contains("Admin sign-in") => "Owner sign-in or Admin role verification failed.",
            _ when stage.StartsWith("Finding docker.exe") => "Open Docker Desktop under this account and reopen Setup. Check the Docker Desktop installation path.",
            _ when stage.Contains("Docker Engine") => "Start Docker Desktop, wait for Engine running and use Linux containers.",
            _ when stage.Contains("Docker Compose") => "Update the Compose plugin included with Docker Desktop.",
            _ when stage.Contains("ghcr.io") || error.Contains("registry") || error.Contains("buildx") => "Check internet access, Docker Buildx and GHCR package access.",
            _ when error.Contains("Docker") || error.Contains("docker.exe") => "Check Docker Desktop, Linux containers, Compose 2.20+ and internet access.",
            _ => "Check Windows permissions, storage, Docker and the selected release."
        };
        throw new SetupProblem($"{stage} failed. {problem}");
    }

    public void InstallManager(string path, byte[] verified)
    {
        var root = Directory.GetParent(Path.GetDirectoryName(path)!)!.FullName;
        ManagerFiles.InstallPair(root, verified, AgentBytes(), fresh: true);
    }

    internal static byte[] AgentBytes()
    {
        var bytes = Resource("RMS-Agent.exe");
        if (bytes.Length < 2 || bytes[0] != 'M' || bytes[1] != 'Z') throw new InvalidDataException();
        return bytes;
    }

    internal static void RemoveShortcuts(string manager)
    {
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (string.IsNullOrWhiteSpace(desktop)) return;
        var link = Path.Combine(desktop, "Restaurant System Manager.lnk");
        var url = Path.Combine(desktop, "Restaurant Management System.url");
        if (File.Exists(link) && !File.GetAttributes(link).HasFlag(FileAttributes.ReparsePoint))
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true)!)!;
            dynamic shortcut = shell.CreateShortcut(link);
            if (string.Equals((string)shortcut.TargetPath, manager, StringComparison.OrdinalIgnoreCase)
                && string.IsNullOrEmpty((string)shortcut.Arguments)) File.Delete(link);
        }
        if (File.Exists(url) && !File.GetAttributes(url).HasFlag(FileAttributes.ReparsePoint)
            && File.ReadAllText(url).Trim() == "[InternetShortcut]\r\nURL=http://localhost:8080/") File.Delete(url);
    }

    public bool CreateShortcuts(string manager)
    {
        try
        {
            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (string.IsNullOrWhiteSpace(desktop)) return false;
            var app = Path.Combine(desktop, "Restaurant Management System.url");
            var link = Path.Combine(desktop, "Restaurant System Manager.lnk");
            if (!File.Exists(link))
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true)!)!;
                dynamic shortcut = shell.CreateShortcut(link);
                shortcut.TargetPath = manager;
                shortcut.WorkingDirectory = Path.GetDirectoryName(manager);
                shortcut.Save();
            }
            if (File.Exists(app)) return false;
            using var writer = new StreamWriter(new FileStream(app, FileMode.CreateNew));
            writer.WriteLine("[InternetShortcut]\r\nURL=http://localhost:8080/");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException or InvalidOperationException)
        {
            return false;
        }
    }

    public void Dispose()
    {
        // This random directory contains only the signed distribution files, never restaurant data.
        try { _workspace.Delete(recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
