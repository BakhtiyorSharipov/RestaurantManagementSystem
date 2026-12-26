using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using RestaurantManagementSystem.Manager.Core;

namespace RestaurantManagementSystem.Manager;

public partial class ManagerUpgrade
{
    private async Task CheckFiles(ReleaseClient client, byte[] kit)
    {
        var installed = ReleasePolicy.InstalledVersion(_root);
        if (installed == null || installed > VersionNumber)
            throw new SetupProblem("Check the installed version and download a matching or newer Setup.");
        var manifest = Path.Combine(_root, "scripts", "restaurant-release.json");
        Regular(_root);
        Regular(Path.Combine(_root, "scripts"));
        Regular(manifest);
        using var receipt = System.Text.Json.JsonDocument.Parse(await File.ReadAllBytesAsync(manifest));
        var original = receipt.RootElement.GetProperty("version").GetString();
        var originalVersion = ReleasePolicy.ParseVersion(original);
        if (originalVersion == null || originalVersion < new Version(1,0,20) || originalVersion > installed)
            throw new SetupProblem("Unsupported original version. Preserve the restaurant and review installation records.");
        if (originalVersion != VersionNumber) kit = await client.ReadOriginalKitAsync(originalVersion);
        if (installed.ToString() != original && installed != VersionNumber)
            throw new SetupProblem("The restaurant has changed releases. Use Manager to update to the current release before recovery.");
        foreach (var dir in new[] { _root + "-Logs", _root + "-Backups" })
        {
            Regular(dir);
            if (Directory.Exists(Path.Combine(dir,"Production"))) Regular(Path.Combine(dir,"Production"));
        }
        Regular(Path.Combine(_root, ".env"));
        if (Directory.Exists(Path.GetDirectoryName(Target))) Regular(Path.GetDirectoryName(Target)!);
        using var zip = new ZipArchive(new MemoryStream(kit));
        foreach (var entry in zip.Entries)
        {
            if (entry.Name == "") continue;
            var path = _root;
            foreach (var part in entry.FullName.Replace('\\','/').Split('/'))
            {
                if (part is "." or ".." or "" || part.Contains(':')) throw new InvalidDataException();
                path = Path.Combine(path, part);
                Regular(path);
            }
            using var stream = entry.Open();
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);
            var expected = buffer.ToArray();
            if (_root == @"C:\RMS" && path.EndsWith(".ps1"))
                expected = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(expected).TrimStart('\uFEFF').Replace(@"D:\RMS", @"C:\RMS"));
            if (!Same(path, expected))
                throw new SetupProblem($"Installed kit mismatch in {entry.Name}. Stop and review the original files.");
        }
    }

    private static void Regular(string path)
    {
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException();
    }

    private static bool Same(string path, byte[] expected)
    {
        Regular(path);
        using var file = File.OpenRead(path);
        return SHA256.HashData(file).SequenceEqual(SHA256.HashData(expected));
    }

    private void Resume(object sender, RoutedEventArgs e) => Recover(false);
    private void Delete(object sender, RoutedEventArgs e) => Recover(true);

    private async void Recover(bool remove)
    {
        if (Progress.IsIndeterminate) return;
        if (remove && Consent.Text != "DELETE RMS DATA")
        {
            Status.Text = "Type DELETE RMS DATA exactly to request removal.";
            return;
        }
        var message = remove
            ? $"Delete the live database and uploads at {_root} after a validated backup? RMS services, network, application tags and tasks will be removed. Keep Docker, WSL and the private recovery archive."
            : $"Verify {_root}, back up, restore Manager and add selected missing tasks? Existing accounts, services and data will stay in place.";
        if (MessageBox.Show(this, message, remove ? "Delete RMS" : "Resume and repair",
            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;

        IsEnabled = false;
        Progress.IsIndeterminate = true;
        Status.Text = "Verifying signed Setup, installed files and local servicesвЂ¦";
        try
        {
            if (Process.GetProcessesByName("RMS-Manager").Length != 0)
                throw new SetupProblem("Close Manager before using Resume or Delete.");
            using var http = new HttpClient(new HttpClientHandler { UseCookies = false, MaxAutomaticRedirections = 4 });
            var client = new ReleaseClient(http, new ProductionSignature());
            var release = await client.CheckAsync(null);
            if (release.Latest != VersionNumber || release.State != ReleaseState.NoInstallation)
                throw new SetupProblem("Use the latest signed RMS-Setup.exe from GitHub Releases.");
            var bytes = await File.ReadAllBytesAsync(Environment.ProcessPath!);
            await client.VerifyManagerAsync(release, bytes, CancellationToken.None);
            await CheckFiles(client, SetupKit.VerifyPackage(release));
            using var kit = new SetupKit(release);
            var helper = SetupKit.Resource("maintenance.ps1");
            var script = Path.Combine(_root, "Manager", "maintenance.ps1");
            if (!remove && File.Exists(Target) && LocalVersion() > VersionNumber)
                throw new SetupProblem("A newer Manager is installed. Download the latest Setup.");
            if (Environment.ProcessPath!.StartsWith(_root + @"\", StringComparison.OrdinalIgnoreCase))
                throw new SetupProblem("Open the signed Setup from Downloads outside the restaurant folder.");
            var progress = new Progress<string>(s => { if (Progress.IsIndeterminate) Status.Text = s; });
            await kit.RunAsync(_root, null, BackupTask.IsChecked == true, ImageTask.IsChecked == true, progress, remove);
            if (remove)
            {
                if (SignIn.Registered(Target)) SignIn.Configure(Target, false);
                SetupKit.RemoveShortcuts(Target);
                Status.Text = $"RMS removed. Keep the protected {_root}-Removed-* archive private. Close Setup before starting a new installation.";
                Next.IsEnabled = false;
                Options.Visibility = Visibility.Collapsed;
                return;
            }
            using var mutex = new Mutex(false, @"Global\RMS-deploy-restaurantmanagementsystem");
            if (!mutex.WaitOne(0)) throw new SetupProblem("Maintenance active. Retry Resume shortly.");
            try
            {
                if (Process.GetProcessesByName("RMS-Manager").Length != 0 ||
                    File.Exists(_root + @"-Logs\Production\pending-release.json"))
                    throw new SetupProblem("Close Manager and check pending releases before resuming.");
                Directory.CreateDirectory(Path.GetDirectoryName(Target)!);
                Regular(Path.GetDirectoryName(Target)!);
                // Each missing file can be reconstructed independently after a power interruption.
                foreach (var (file, data) in new[] { (script, helper), (Target, bytes) })
                {
                    if (!File.Exists(file)) { using var output = new FileStream(file, FileMode.CreateNew); output.Write(data); }
                }
                if (!Same(script, helper) || !Same(Target, bytes)) ManagerFiles.Replace(_root, bytes, helper);
                if (!Same(script, helper) || !Same(Target, bytes)) throw new InvalidDataException();
                ManagerFiles.RecordInstallation(Target, bytes, helper);
                kit.CreateShortcuts(Target);
                var startup = Startup.IsChecked != true || SignIn.Configure(Target, true);
                _done = true;
                Next.IsEnabled = true;
                Next.Content = "Open Manager";
                Status.Text = $"Manager {VersionNumber} verified. Check Overview and backup history." +
                    (startup ? "" : " Enable sign-in manually in Manager.");
            }
            finally { mutex.ReleaseMutex(); }
        }
        catch (SetupProblem ex) { Status.Text = ex.Message; }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Status.Text = "Recovery incomplete. Check the signed installer, installation files, Docker, permissions and RMS logs. Preserve all data and any recovery archive.";
        }
        finally { IsEnabled = true; Progress.IsIndeterminate = false; Consent.Clear(); }
    }
}
