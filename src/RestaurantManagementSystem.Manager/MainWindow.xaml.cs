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
        var root = development ? Environment.CurrentDirectory : @"D:\RMS";
        DataContext = new ReleasesViewModel(new ReleaseClient(_http, new ProductionSignature()), root, _closed.Token);
    }

    private async void UpdateNow(object sender, RoutedEventArgs e) =>
        await ((ReleasesViewModel)DataContext).UpdateAsync();

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        if (DataContext is ReleasesViewModel { Updating: true }) e.Cancel = true;
    }

    protected override void OnClosed(EventArgs e)
    {
        _closed.Cancel();
        _closed.Dispose();
        _http.Dispose();
        base.OnClosed(e);
    }
}
