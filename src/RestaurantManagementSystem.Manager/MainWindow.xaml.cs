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
        // Installed PCs always use the Production folder. A developer can explicitly select the checkout.
        var development = Environment.GetCommandLineArgs().Contains("--checkout") &&
            File.Exists(Path.Combine(Environment.CurrentDirectory, "RestaurantManagementSystem.sln"));
        var installedOnC = AppContext.BaseDirectory.Equals(@"C:\RMS\Manager\", StringComparison.OrdinalIgnoreCase);
        var root = development ? Environment.CurrentDirectory : installedOnC ? @"C:\RMS" : @"D:\RMS";
        DataContext = new ReleasesViewModel(new ReleaseClient(_http, new ProductionSignature()), root, _closed.Token);
        Loaded += async (_, _) => await ((ReleasesViewModel)DataContext).MaintainAsync(Operation.Status);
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
