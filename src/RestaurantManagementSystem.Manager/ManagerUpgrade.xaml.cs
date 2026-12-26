using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;
using RestaurantManagementSystem.Manager.Core;

namespace RestaurantManagementSystem.Manager;

public partial class ManagerUpgrade : Window
{
    internal static Version Build => typeof(App).Assembly.GetName().Version!;
    internal static Version VersionNumber => new(Build.Major, Build.Minor, Build.Build);
    private readonly string _root;
    private string Target => Path.Combine(_root, "Manager", "RMS-Manager.exe");
    private bool _done;

    public ManagerUpgrade(string root, bool managerOnly = false)
    {
        InitializeComponent();
        _root = root;
        if (managerOnly) Options.Visibility = Visibility.Collapsed;
        Loaded += (_, _) => Review();
        Closing += (_, e) => e.Cancel = Progress.IsIndeterminate;
    }

    private void Review()
    {
        Details.Text = $"{_root}    •    Manager package {VersionNumber}";
        try
        {
            if (!File.Exists(Target) || !File.Exists(Path.Combine(_root, "Manager", "maintenance.ps1")))
            {
                Status.Text = "Manager installation is incomplete. Use Resume once Docker and the restaurant are running.";
                return;
            }
            ManagerFiles.Validate(_root);
            var app = ReleasePolicy.InstalledVersion(_root);
            if (app > VersionNumber) throw new InvalidDataException();
            Details.Text += $"    •    Restaurant {app}";
            if (LocalVersion() == VersionNumber && (!Same(Target, File.ReadAllBytes(Environment.ProcessPath!)) ||
                !Same(Path.Combine(_root,"Manager","maintenance.ps1"), SetupKit.Resource("maintenance.ps1"))))
            {
                Status.Text = "Manager integrity check failed. Check Windows for threats before using Resume to repair.";
                return;
            }
            if (LocalVersion() == VersionNumber)
                ManagerFiles.VerifyInstallation(Target, SetupKit.Resource("maintenance.ps1"));
            if (LocalVersion() >= VersionNumber)
            {
                Status.Text = "Manager is already at this version or newer. Open Manager to check restaurant updates.";
                Next.Content = "Open Manager";
                _done = true;
            }
            else Status.Text = "The latest release, installation kit and executable signatures will be checked before replacement.";
            Next.IsEnabled = true;
        }
        catch { Status.Text = "Check the installed Manager, folder permissions and any pending deployment. Fresh installation is blocked to protect your data."; }
    }

    private Version LocalVersion()
    {
        var info = FileVersionInfo.GetVersionInfo(Target);
        return new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart);
    }

    private void Dismiss(object sender, RoutedEventArgs e) => Close();

    private async void Advance(object sender, RoutedEventArgs e)
    {
        if (_done)
        {
            try { Process.Start(new ProcessStartInfo(Target) { WorkingDirectory = _root, UseShellExecute = false }); Close(); }
            catch { Status.Text = "Open Manager using the desktop shortcut."; }
            return;
        }
        Next.IsEnabled = Cancel.IsEnabled = false;
        Progress.IsIndeterminate = true;
        Status.Text = "Checking signed release and Manager package…";
        try
        {
            using var http = new HttpClient(new HttpClientHandler { UseCookies = false, MaxAutomaticRedirections = 4 });
            var client = new ReleaseClient(http, new ProductionSignature());
            var release = await client.CheckAsync(null);
            if (release.Latest != VersionNumber || release.State != ReleaseState.NoInstallation)
                throw new SetupProblem("Could not confirm this is the latest signed package. Check internet access and download the latest RMS-Setup.exe.");
            SetupKit.VerifyPackage(release);
            var bytes = await File.ReadAllBytesAsync(Environment.ProcessPath!);
            await client.VerifyManagerAsync(release, bytes, CancellationToken.None);
            using var mutex = new Mutex(false, @"Global\RMS-deploy-restaurantmanagementsystem");
            if (!mutex.WaitOne(0)) throw new SetupProblem("Restaurant maintenance is active. Wait for it to finish and retry.");
            try
            {
                if (Process.GetProcessesByName("RMS-Manager").Length != 0)
                    throw new SetupProblem("Close the running RMS Manager, then retry.");
                if (ReleasePolicy.InstalledVersion(_root) > VersionNumber || LocalVersion() >= VersionNumber)
                    throw new InvalidDataException();
                var helper = SetupKit.Resource("maintenance.ps1");
                ManagerFiles.Replace(_root, bytes, helper);
                ManagerFiles.RecordInstallation(Target, bytes, helper);
            }
            finally { mutex.ReleaseMutex(); }
            _done = true;
            Status.Text = $"Manager {VersionNumber} installed. Restaurant version unchanged. Open Manager and refresh Overview.";
            Next.Content = "Open Manager";
        }
        catch (SetupProblem problem) { Status.Text = problem.Message; }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Status.Text = "Update could not be verified. Close Manager, check the signed download and folder permissions, then retry. Keep the installation and any .previous files.";
        }
        finally { Progress.IsIndeterminate = false; Next.IsEnabled = Cancel.IsEnabled = true; }
    }
}
