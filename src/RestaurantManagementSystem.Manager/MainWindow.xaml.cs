using System.IO;
using System.Net.Http;
using System.Windows;
using RestaurantManagementSystem.Manager.Core;

namespace RestaurantManagementSystem.Manager;

public partial class MainWindow : Window
{
    private readonly CancellationTokenSource _closed = new();
    private readonly HttpClient _http = new(new HttpClientHandler { UseCookies = false, MaxAutomaticRedirections = 4 });

    public MainWindow()
    {
        InitializeComponent();
        RefreshStartup();
        // Installed PCs always use the Production folder. A developer can explicitly select the checkout.
        var development = Environment.GetCommandLineArgs().Contains("--checkout") &&
            File.Exists(Path.Combine(Environment.CurrentDirectory, "RestaurantManagementSystem.sln"));
        var installedOnC = AppContext.BaseDirectory.Equals(@"C:\RMS\Manager\", StringComparison.OrdinalIgnoreCase);
        var root = development ? Environment.CurrentDirectory : installedOnC ? @"C:\RMS" : @"D:\RMS";
        DataContext = new ReleasesViewModel(new ReleaseClient(_http, new ProductionSignature()), root, _closed.Token);
        Loaded += async (_, _) => await ((ReleasesViewModel)DataContext).MaintainAsync(Operation.Status);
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
            var on = SignIn.Registered(Environment.ProcessPath!);
            SignInButton.Content = on ? "Disable at sign-in" : "Enable at sign-in";
            SignInButton.Tag = !on;
            SignInButton.IsEnabled = true;
            StartupInfo.Text = (on ? "Registered for this account. Check Windows Startup apps after reboot. " :
                "Automatic Docker startup and health checks are off for this account. ") + SignIn.SleepStatus();
        }
        catch { StartupInfo.Text = "Could not read Windows startup settings."; }
    }

    private void ToggleStartup(object sender, RoutedEventArgs e)
    {
        if (SignInButton.Tag is not bool enable || !SignInButton.IsEnabled) return;
        var prompt = enable ? "Start Docker Desktop and check Production services after you sign in?" :
            "Remove the Manager sign-in check for this Windows account? Docker's own settings will stay unchanged.";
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
            Operation.Disable => "Disable nightly Production backups? New automatic backups will stop until you enable them again.",
            Operation.Enable => "Enable the existing nightly Production backup task with its current schedule and retention settings?",
            Operation.Recover => "Start Docker Desktop if needed and start stopped Production services, including the database? Docker may also resume other containers under its restart policies.",
            Operation.Restart => "Restart the Production API and frontend? Stop taking orders first. The database will keep running.",
            Operation.Backup => "Create a manual Production backup on drive D? Manual backups are kept until you remove them.",
            _ => null // Rollback confirmation is inside the deployer after preflight.
        };
        if (question != null && MessageBox.Show(this, $"{question}\n\n{vm.Root}", "Restaurant System Manager",
            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        await vm.MaintainAsync(action);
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
