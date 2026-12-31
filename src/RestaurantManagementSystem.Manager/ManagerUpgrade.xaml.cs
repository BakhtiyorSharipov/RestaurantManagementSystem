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
            ManagerFiles.Validate(_root, repair: true);
            var app = ReleasePolicy.InstalledVersion(_root);
            if (app > VersionNumber) throw new InvalidDataException();
            Details.Text += $"    •    Restaurant {app}";
            if (!File.Exists(Target))
            {
                Status.Text = "Manager is missing. Use Repair Manager to restore it without changing restaurant services.";
                return;
            }
            if (LocalVersion() > VersionNumber)
            {
                Status.Text = "A newer Manager is installed. Download the latest signed Setup.";
                RepairButton.IsEnabled = false;
                return;
            }
            if (LocalVersion() == VersionNumber)
            {
                VerifyLocal();
                Status.Text = "Manager is up to date.";
                Next.Content = "Open Manager";
                _done = true;
            }
            else Status.Text = "The latest release, installation kit and executable signatures will be checked before replacement.";
            Next.IsEnabled = true;
        }
        catch { Status.Text = "Manager could not be verified. Check for threats and pending deployments, then use Repair Manager."; }
    }

    private Version LocalVersion()
    {
        var info = FileVersionInfo.GetVersionInfo(Target);
        return new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart);
    }

    private void Dismiss(object sender, RoutedEventArgs e) => Close();

    private void VerifyLocal()
    {
        ManagerFiles.VerifyInstallation(Target);
        var agent = RestaurantManagementSystem.Operations.Core.AgentRegistration.PathFor(Target);
        ManagerFiles.VerifyInstallation(agent);
        if (!Same(agent, SetupKit.AgentBytes())) throw new InvalidDataException();
        if (!Same(Target, File.ReadAllBytes(Environment.ProcessPath!))) throw new InvalidDataException();
    }

    private void Repair(object sender, RoutedEventArgs e) => Run(true);
    private void Advance(object sender, RoutedEventArgs e) => Run(false);

    private async void Run(bool repair)
    {
        if (Progress.IsIndeterminate) return;
        if (_done && !repair)
        {
            try
            {
                VerifyLocal();
                Process.Start(new ProcessStartInfo(Target) { WorkingDirectory = _root, UseShellExecute = false });
                Close();
            }
            catch { Status.Text = "Check the installed files and use Repair Manager."; }
            return;
        }
        var enabled = Next.IsEnabled;
        RepairButton.IsEnabled = Options.IsEnabled = Next.IsEnabled = Cancel.IsEnabled = false;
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
            using var pause = await AgentSession.PauseAsync(Target);
            using var mutex = new Mutex(false, @"Global\RMS-deploy-restaurantmanagementsystem");
            if (!mutex.WaitOne(0)) throw new SetupProblem("Restaurant maintenance is active. Wait for it to finish and retry.");
            try
            {
                if (Process.GetProcessesByName("RMS-Manager").Length != 0)
                    throw new SetupProblem("Close the running RMS Manager, then retry.");
                if (System.IO.Path.Exists(System.IO.Path.Combine(_root + "-Logs", "Production", "pending-release.json")))
                    throw new SetupProblem("An update did not finish. Open Manager and choose Resolve interrupted update on Overview first.");
                ManagerFiles.Validate(_root, repair);
                if (ReleasePolicy.InstalledVersion(_root) > VersionNumber ||
                    (File.Exists(Target) && (LocalVersion() > VersionNumber || (!repair && LocalVersion() == VersionNumber))))
                    throw new InvalidDataException();
                ManagerFiles.InstallPair(_root, bytes, SetupKit.AgentBytes());
            }
            finally { mutex.ReleaseMutex(); }
            _done = true;
            Status.Text = $"Manager {VersionNumber} installed. Restaurant version unchanged. Open Manager and refresh Overview.";
            Next.Content = "Open Manager";
        }
        catch (SetupProblem problem) { Status.Text = problem.Message; }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Status.Text = "Manager replacement could not be verified. Close Manager, check the signed download and folder permissions, then retry. Keep the installation and any .previous files.";
        }
        finally
        {
            Progress.IsIndeterminate = false;
            RepairButton.IsEnabled = Options.IsEnabled = Cancel.IsEnabled = true;
            Next.IsEnabled = _done || enabled;
        }
    }
}
