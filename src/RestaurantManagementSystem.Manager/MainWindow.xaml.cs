using RestaurantManagementSystem.Operations.Core;
using System.IO;
using System.Net.Http;
using System.Windows;
using RestaurantManagementSystem.Manager.Core;

namespace RestaurantManagementSystem.Manager;

public partial class MainWindow : Window
{
    private readonly CancellationTokenSource _closed = new();
    private readonly HttpClient _http = new(new HttpClientHandler { UseCookies = false, MaxAutomaticRedirections = 4 });

    private void External(object sender, RoutedEventArgs e) =>
        new ExternalWindow(((ReleasesViewModel)DataContext).Root) { Owner = this }.ShowDialog();

    public MainWindow()
    {
        InitializeComponent();
        RefreshStartup();
        // Installed PCs always use the Production folder. A developer can explicitly select the checkout.
        var development = Environment.GetCommandLineArgs().Contains("--checkout") &&
            File.Exists(Path.Combine(Environment.CurrentDirectory, "RestaurantManagementSystem.sln"));
        var installedOnC = AppContext.BaseDirectory.Equals(@"C:\RMS\Manager\", StringComparison.OrdinalIgnoreCase);
        var root = development ? Environment.CurrentDirectory : installedOnC ? @"C:\RMS" : @"D:\RMS";
        if (!development && SignIn.Installed(Environment.ProcessPath))
        {
            ManagerPanel.Visibility = Visibility.Visible;
            ManagerBuild.Text = $"Manager {ManagerUpgrade.VersionNumber}";
        }
        DataContext = new ReleasesViewModel(new ReleaseClient(_http, new ProductionSignature()), root, _closed.Token);
        Loaded += async (_, _) => await ((ReleasesViewModel)DataContext).MaintainAsync(Operation.Status);
    }

    private async void UpdateManager(object sender, RoutedEventArgs e)
    {
        if (DataContext is not ReleasesViewModel vm || vm.Busy || !SignIn.Installed(Environment.ProcessPath)) return;
        var recovery = ReferenceEquals(sender, RepairButton);
        IsEnabled = false;
        try
        {
            ManagerStatus.Text = "Checking the latest signed Manager…";
            var client = new ReleaseClient(_http, new ProductionSignature());
            var release = await client.CheckAsync(null, _closed.Token);
            if (release.State != ReleaseState.NoInstallation || release.Latest == null)
                throw new InvalidDataException();
            if (!recovery && release.Latest <= ManagerUpgrade.VersionNumber)
            {
                ManagerStatus.Text = "No newer Manager available.";
                return;
            }
            var question = recovery
                ? "Download verified Setup and close Manager? You can then repair Manager, resume setup or review removal. No data will be changed until you confirm."
                : $"Download Manager {release.Latest} and close this window? Review the update in the signed updater before it replaces any files.";
            if (MessageBox.Show(this, question, recovery ? "Repair or remove" : "Update Manager", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            {
                ManagerStatus.Text = "Manager update cancelled.";
                return;
            }
            ManagerStatus.Text = "Downloading and verifying the signed Manager package…";
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_closed.Token);
            timeout.CancelAfter(TimeSpan.FromMinutes(15));
            var bytes = await client.VerifyManagerAsync(release, null, timeout.Token);
            var folder = ManagerFiles.Validate(vm.Root);
            if (recovery) folder = Directory.CreateTempSubdirectory("RMS-Recovery-").FullName;
            var path = Path.Combine(folder, recovery ? "RMS-Setup.exe" : "RMS-Manager-Update.exe");
            if (File.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) throw new IOException();
            var temp = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".download");
            try
            {
                await using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                    await file.WriteAsync(bytes, timeout.Token);
                timeout.Token.ThrowIfCancellationRequested();
                File.Move(temp, path, true);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path, recovery ? "--recovery" : "--manager-only")
                { UseShellExecute = false, WorkingDirectory = folder });
            Close();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            ManagerStatus.Text = "Could not verify or launch the update. Check internet access, free space and any pending restaurant update.";
        }
        finally { IsEnabled = true; }
    }

    private void ConnectDevices(object sender, RoutedEventArgs e) =>
        new NetworkWindow { Owner = this }.ShowDialog();

    private void RefreshStartup()
    {
        SignInButton.IsEnabled = false;
        SignInButton.Content = "Sign-in unavailable";
        StartupInfo.Text = "Sign-in registration requires the installed Manager. " + SignIn.SleepStatus();
        if (!SignIn.Installed(Environment.ProcessPath) || Environment.GetCommandLineArgs().Contains("--checkout")) return;
        try
        {
            var mode = AgentRegistration.Read(Environment.ProcessPath!);
            var on = mode is StartupMode.Agent or StartupMode.Legacy;
            SignInButton.Content = on ? "Disable at sign-in" : "Enable Agent at sign-in";
            SignInButton.Tag = !on;
            SignInButton.IsEnabled = mode != StartupMode.Conflict;
            var root = Directory.GetParent(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar))!.FullName;
            var text = mode switch
            {
                StartupMode.Agent => AgentSession.Running() ? "Agent running." : "Agent enabled. Sign in again to start monitoring.",
                StartupMode.Legacy => "Legacy sign-in checks enabled. Disable and re-enable to opt into Agent recovery.",
                StartupMode.Conflict => "Another startup command owns this entry. Check Windows startup settings.",
                _ => "Automatic startup and monitoring are off for this account."
            };
            StartupInfo.Text = text + " " + SignIn.SleepStatus();
            if (mode == StartupMode.Agent && AgentJournal.Recent(root).FirstOrDefault() is { } last)
                StartupInfo.Text += Environment.NewLine + last;
        }
        catch { StartupInfo.Text = "Could not read Windows startup settings."; }
    }

    private void ToggleStartup(object sender, RoutedEventArgs e)
    {
        if (SignInButton.Tag is not bool enable || !SignInButton.IsEnabled) return;
        var prompt = enable ? "At sign-in, start Docker Desktop and recover stopped restaurant services. Continue monitoring and restart stopped services automatically while signed in? Disable before intentional stops." :
            "Stop automatic monitoring and remove startup for this Windows account? Docker's own settings will stay unchanged.";
        if (MessageBox.Show(this, prompt, "Windows startup", MessageBoxButton.YesNo,
            MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        var ok = SignIn.Configure(Environment.ProcessPath!, enable);
        RefreshStartup();
        if (!ok) StartupInfo.Text = "Registration failed. Check Windows permissions and existing startup entries.";
    }

    private async void Maintain(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string tag } || !Enum.TryParse<Operation>(tag, out var action)) return;
        var vm = (ReleasesViewModel)DataContext;
        if (vm.Busy) return;
        var question = action switch
        {
            Operation.EnableImages => "Enable scheduled cleanup of old Production images with the existing schedule?",
            Operation.DisableImages => "Pause scheduled image cleanup until you enable it again?",
            Operation.Disable => "Disable nightly Production backups? New automatic backups will stop until you enable them again.",
            Operation.Enable => "Enable the existing nightly Production backup task with its current schedule and retention settings?",
            Operation.Recover => "Start Docker Desktop if needed and start stopped Production services, including the database? Docker may also resume other containers under its restart policies.",
            Operation.Restart => "Restart the Production API and frontend? Stop taking orders first. The database will keep running.",
            Operation.Backup => $"Create a manual Production backup in {vm.BackupPath}? Manual backups are kept until you remove them.",
            Operation.Resolve => "Finish or undo the update that was interrupted? Stop taking orders first. If the database was already updated, the update is finished. Otherwise the previous version is restored. The database is never downgraded, and the backup taken before the update is checked first.",
            Operation.Rollback => $"Roll back Production at {vm.Root} to {vm.Panel.Previous}? Stop taking orders first. A backup will be created. Only the application versions change.",
            _ => null
        };
        if (question != null && MessageBox.Show(this, $"{question}\n\n{vm.Root}", "Restaurant System Manager",
            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        await vm.MaintainAsync(action);
        if (action == Operation.Status) RefreshStartup();
    }

    private async void ResetOwner(object sender, RoutedEventArgs e)
    {
        var vm = (ReleasesViewModel)DataContext;
        if (vm.Busy || !vm.CanBackup) return;
        var password = OwnerPasswordWindow.Ask(this);
        if (password == null) return;
        await vm.MaintainAsync(Operation.ResetOwner, password);
    }

    private async void UpdateNow(object sender, RoutedEventArgs e) =>
        await ((ReleasesViewModel)DataContext).UpdateAsync();

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        if (DataContext is ReleasesViewModel vm && (vm.Updating || vm.Mutating)) e.Cancel = true;
    }

    protected override void OnClosed(EventArgs e)
    {
        _closed.Cancel();
        _closed.Dispose();
        _http.Dispose();
        base.OnClosed(e);
    }
}
