using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using RestaurantManagementSystem.Manager.Core;

namespace RestaurantManagementSystem.Manager;

public partial class SetupWindow : Window
{
    private readonly HttpClient _http = new(new HttpClientHandler { UseCookies = false, MaxAutomaticRedirections = 4 });
    private int _step = 1;
    private bool _busy;
    private Version? _version;
    private string Root => Drives.SelectedIndex == 0 ? @"D:\RMS" : @"C:\RMS";
    private string ManagerPath => Path.Combine(Root, "Manager", "RMS-Manager.exe");

    public SetupWindow()
    {
        InitializeComponent();
        PowerNote.Text = SignIn.SleepStatus();
        Drives.Items.Add(@"D:\    Local restaurant drive");
        Drives.Items.Add(@"C:\    Windows drive");
        Drives.SelectionChanged += (_, _) => Folders.Text = $"{Root}     •     {Root}-Backups     •     {Root}-Logs";
        Drives.SelectedIndex = Directory.Exists(@"D:\") ? 0 : 1;
    }

    private void Page(int step)
    {
        _step = step;
        (Heading.Text, Intro.Text, Stage.Text, Next.Content) = step switch
        {
            1 => ("Set up a new restaurant", "Select a drive and check the computer again.", "1 of 4     •     This computer", "Check this PC"),
            2 => ("Restaurant owner", $"Signed release {_version} verified. Create the first restaurant administrator.", "2 of 4     •     Owner", "Review"),
            3 => ("Ready to install", "Keep the computer connected to power and the internet during setup.", "3 of 4     •     Review", "Install"),
            4 => ("Your restaurant is ready", "Owner login, services and the initial backup passed verification.", "4 of 4     •     Complete", "Finish"),
            _ => ("Installation needs attention", "Setup stopped. Preserve any folders, database and Docker resources already created.", "Setup stopped", "Close")
        };
        Back.Visibility = step is 2 or 3 ? Visibility.Visible : Visibility.Collapsed;
        Requirements.Visibility = step == 1 ? Visibility.Visible : Visibility.Collapsed;
        OwnerPage.Visibility = step == 2 ? Visibility.Visible : Visibility.Collapsed;
        Summary.Visibility = step is 3 or 5 ? Visibility.Visible : Visibility.Collapsed;
        Finish.Visibility = step == 4 ? Visibility.Visible : Visibility.Collapsed;
        Status.Text = "";
        Scroll.ScrollToHome();
    }

    private void Resume(object sender, RoutedEventArgs e)
    {
        if (_busy || !File.Exists(Path.Combine(Root, ".env"))) return;
        var recovery = new ManagerUpgrade(Root);
        recovery.BackupTask.IsChecked = Nightly.IsChecked;
        recovery.ImageTask.IsChecked = Images.IsChecked;
        recovery.Startup.IsChecked = AutoStart.IsChecked;
        Application.Current.MainWindow = recovery;
        recovery.Show();
        Close();
    }

    private void GoBack(object sender, RoutedEventArgs e)
    {
        if (_step == 2) { Password.Clear(); Confirm.Clear(); }
        Page(_step - 1);
    }

    private void Report(string message, bool error = false)
    {
        Status.Foreground = error ? Brushes.DarkRed : Brushes.DarkGreen;
        Status.Text = message;
    }

    private async void Advance(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        if (_step >= 4) { Close(); return; }
        if (_step == 2)
        {
            if (!Regex.IsMatch(Password.Password, @"\A[A-Za-z0-9._!@%+-]{14,64}\z") ||
                Password.Password != Confirm.Password)
            {
                Report("Check the allowed characters, length and matching password.", true);
                return;
            }
            Summary.Text = $"Production    v{_version}    •    Signed kit verified\n" +
                $"Application    {Root}    •    http://localhost:8080\nBackups    {Root}-Backups\nLogs    {Root}-Logs\n" +
                "New PostgreSQL database and uploads\nOwner    admin   (Admin)\nInitial backup    Required\n" +
                (AutoStart.IsChecked == true ? "Windows sign-in    Start Docker and check services\n" : "Windows sign-in    No change\n") +
                (Nightly.IsChecked == true ? "Nightly backups    02:00    •    Keep 5 nightly and 3 pre-release\n" : "Nightly backups    Off\n") +
                (Images.IsChecked == true ? "Image retention    03:00\n" : "Image retention    Off\n") +
                "Install Manager and create desktop shortcuts";
            Page(3);
            return;
        }

        bool install = _step == 3;
        _busy = true;
        Next.IsEnabled = Back.IsEnabled = Requirements.IsEnabled = false;
        Progress.Visibility = Visibility.Visible;
        Progress.IsIndeterminate = true;
        try
        {
            if (!install)
            {
                if (RuntimeInformation.OSArchitecture != Architecture.X64)
                    throw new SetupProblem("Setup requires Windows x64.");
                foreach (var path in new[] { @"C:\", Root[..3] })
                {
                    var drive = new DriveInfo(path);
                    if (!drive.IsReady || drive.DriveType != DriveType.Fixed || drive.DriveFormat != "NTFS" ||
                        drive.AvailableFreeSpace < 10L * 1024 * 1024 * 1024)
                        throw new SetupProblem($"Check {path} for a fixed NTFS volume with at least 10 GiB free.");
                }
                foreach (var root in new[] { @"C:\RMS", @"D:\RMS" })
                    if (Directory.Exists(root) || Directory.Exists(root + "-Backups") || Directory.Exists(root + "-Logs"))
                        throw new SetupProblem("Existing restaurant files detected. Use the installed Manager for updates. Setup will not replace data.");
                if (IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(x => x.Port == 8080))
                    throw new SetupProblem("Port 8080 is in use. Check for an existing restaurant server before retrying.");
            }
            Report("Checking GitHub Releases and verifying the signed installation kit…");
            var release = await new ReleaseClient(_http, new ProductionSignature()).CheckAsync(null);
            if (release.State != ReleaseState.NoInstallation || release.Latest == null ||
                (install && release.Latest != _version))
                throw new SetupProblem($"Cannot confirm the latest signed release ({release.State}). Check internet access and download the latest Setup.");
            _version = release.Latest;
            var progress = new Progress<string>(s => { if (_busy) Report(s); });
            byte[]? bytes = null;
            if (install)
            {
                bytes = await File.ReadAllBytesAsync(Environment.ProcessPath!);
                await new ReleaseClient(_http, new ProductionSignature()).VerifyManagerAsync(release, bytes, CancellationToken.None);
            }
            using var kit = new SetupKit(release);
            await kit.RunAsync(Root, install ? Password.Password : null, Nightly.IsChecked == true, Images.IsChecked == true, progress);
            if (!install)
            {
                Page(2);
                Password.Focus();
                return;
            }
            Password.Clear();
            Confirm.Clear();
            kit.InstallManager(ManagerPath, bytes!);
            StartupNote.Text = AutoStart.IsChecked != true ? "Start Docker manually or use Manager to enable sign-in checks." :
                SignIn.Configure(ManagerPath, true) ? "Startup registered. Sign in with this Windows account after a reboot." :
                "Startup registration failed. Open Manager to retry. Start Docker manually in the meantime.";
            Page(4);
            Report(kit.CreateShortcuts(ManagerPath) ? "Both desktop shortcuts are ready." :
                $"Some shortcuts were unavailable or already exist. Manager is at {ManagerPath}.");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (install)
            {
                Password.Clear();
                Confirm.Clear();
                Page(5);
                if (File.Exists(Path.Combine(Root, ".env"))) ResumeButton.Visibility = Visibility.Visible;
                Summary.Text = $"Check Docker Desktop and {Root}-Logs. If setup created any restaurant resources, inspect them before retrying. Do not delete volumes or overwrite configuration.";
            }
            Report(ex is SetupProblem ? ex.Message : "Setup could not verify the kit or complete this step. Check the signed download, disk permissions and Docker Desktop.", true);
        }
        finally
        {
            _busy = false;
            Next.IsEnabled = Back.IsEnabled = Requirements.IsEnabled = true;
            Progress.IsIndeterminate = false;
            Progress.Visibility = Visibility.Collapsed;
        }
    }

    private void Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch { Report("Could not open " + path, true); }
    }
    private void DockerHelp(object sender, RoutedEventArgs e) => Open("https://docs.docker.com/desktop/setup/install/windows-install/");
    private void WslHelp(object sender, RoutedEventArgs e) => Open("https://learn.microsoft.com/en-us/windows/wsl/install");
    private void StartDocker(object sender, RoutedEventArgs e)
    {
        var path = DockerPaths.Current().Desktop;
        if (path != null) Open(path);
        else Report("Open Docker Desktop from Start or install it using the guide.", true);
    }
    private void OpenSite(object sender, RoutedEventArgs e) => Open("http://localhost:8080/");
    private void ConnectDevices(object sender, RoutedEventArgs e) =>
        new NetworkWindow { Owner = this }.ShowDialog();

    private void OpenManager(object sender, RoutedEventArgs e) => Open(ManagerPath);
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_busy) e.Cancel = true;
    }
    protected override void OnClosed(EventArgs e)
    {
        _http.Dispose();
        base.OnClosed(e);
    }
}
