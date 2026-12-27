using RestaurantManagementSystem.Operations.Core;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Net.NetworkInformation;
using System.Text;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using RestaurantManagementSystem.Manager.Core;

namespace RestaurantManagementSystem.Manager;

internal sealed class SetupProblem(string message) : Exception(message);

internal sealed class SetupKit
{
    private readonly byte[] archive;
    private readonly ReleasePlan plan;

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
        using var content = new MemoryStream();
        manifest.CopyTo(content);
        if (ReleasePlan.Parse(content.ToArray()).Version != ManagerUpgrade.VersionNumber.ToString())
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
        archive = VerifyPackage(release);
        using var kit = new ZipArchive(new MemoryStream(archive));
        using var manifest = kit.Entries.Single(e => e.FullName.Replace('\\', '/') == "scripts/restaurant-release.json").Open();
        using var data = new MemoryStream();
        manifest.CopyTo(data);
        plan = ReleasePlan.Parse(data.ToArray());
    }

    private static void PrivateDirectory(string path)
    {
        if (Path.Exists(path)) throw new SetupProblem("This installation folder already exists.");
        using var user = WindowsIdentity.GetCurrent();
        var acl = new DirectorySecurity();
        acl.SetAccessRuleProtection(true, false);
        foreach (var sid in new[] { user.User!, new SecurityIdentifier("S-1-5-18"), new SecurityIdentifier("S-1-5-32-544") })
            acl.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        var dir = new DirectoryInfo(path);
        dir.Create(acl);
        ProductionRecords.Regular(path);
        if (!dir.GetAccessControl().AreAccessRulesProtected) throw new InvalidDataException();
    }

    private void Materialize(string root)
    {
        foreach (var suffix in new[] { "", "-Logs", "-Backups" }) PrivateDirectory(root + suffix);
        using var kit = new ZipArchive(new MemoryStream(archive));
        kit.ExtractToDirectory(root, false);
        if (root == @"C:\RMS")
            foreach (var script in Directory.GetFiles(Path.Combine(root, "scripts"), "*.ps1"))
                File.WriteAllText(script, File.ReadAllText(script).Replace(@"D:\RMS", @"C:\RMS"), new UTF8Encoding(false));
        if (RestaurantSchedule.InstalledPin(root) != RestaurantSchedule.PackagePin(archive, root)) throw new InvalidDataException();
    }

    private static void EmptyServer(string root)
    {
        foreach (var drive in new[] { @"C:\", root[..3] })
        {
            var disk = new DriveInfo(drive);
            if (!disk.IsReady || disk.DriveType != DriveType.Fixed || disk.DriveFormat != "NTFS" ||
                disk.AvailableFreeSpace < 10L * 1024 * 1024 * 1024)
                throw new SetupProblem($"Check {drive} for a fixed NTFS volume with at least 10 GiB free.");
        }
        foreach (var drive in new[] { @"C:\RMS", @"D:\RMS" })
            foreach (var suffix in new[] { "", "-Logs", "-Backups" })
                if (Path.Exists(drive + suffix)) throw new SetupProblem("Existing restaurant files detected. Use Resume.");
        if (IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(x => x.Port == 8080))
            throw new SetupProblem("TCP port 8080 is in use.");
        ProductionTasks.AssertEmpty();
    }

    public Task RunAsync(string root, string? password, IProgress<string> progress, bool? remove = null,
        string? restore = null, string? receipt = null, bool applyRestore = false, string? schedulePin = null)
    {
        if (root is not (@"C:\RMS" or @"D:\RMS")) throw new InvalidDataException();
        var cli = DockerPaths.Current().Cli ?? throw new SetupProblem("Check Docker Desktop for this account.");
        var site = new Restaurant(Deployment.Production, plan.Version);
        return MaintenanceGate.RunAsync(site, _ =>
        {
            var step = "Checking this installation";
            void Report(string value)
            {
                step = value.TrimEnd('…');
                progress.Report(value);
            }
            var ops = new Lifecycle(root, root, new LocalCommands(cli, Path.GetDirectoryName(cli)!), Report);
            try
            {
                if (remove == null)
                    ops.Install(plan, password, restore, receipt, password != null || applyRestore, () => EmptyServer(root), () => Materialize(root));
                else
                {
                    var pin = schedulePin ?? throw new InvalidDataException();
                    void Check()
                    {
                        ProductionTasks.Configure(root, pin, false, false, true);
                        if (remove.Value)
                        {
                            dynamic policy = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2", true)!)!;
                            foreach (dynamic rule in policy.Rules)
                                if ((string)rule.Name == "Restaurant System Manager (LAN 8080)")
                                    throw new SetupProblem("Remove the LAN rule under Connect devices first.");
                            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                                @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\FirewallRules");
                            if (key == null || key.GetValue("RMS-Restaurant-LAN-8080") != null)
                                throw new SetupProblem("Check the RMS firewall rule before removal.");
                        }
                    }
                    Check();
                    var original = ReleasePlan.Parse(File.ReadAllBytes(Path.Combine(root, "scripts", "restaurant-release.json")));
                    var current = ReleasePolicy.InstalledVersion(root)?.ToString() == original.Version ? original : plan;
                    ops.Recover(current, original, remove.Value, Check, PrivateDirectory, () => ProductionTasks.RemoveOwned(root, pin), pin);
                }
            }
            catch (Exception ex) when (ex is not (SetupProblem or OutOfMemoryException))
            {
                // Process output can include credentials. Only show controlled progress labels.
                var help = remove == true ? "Inspect the private archive, tasks and Docker resources before retrying."
                    : restore != null ? "Check the trusted backup, disk space and image compatibility. Preserve the source."
                    : "Check Docker Desktop, the selected drive and RMS logs. Preserve existing files and data.";
                throw new SetupProblem($"{step} failed. {help}");
            }
            return Task.CompletedTask;
        });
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
}
