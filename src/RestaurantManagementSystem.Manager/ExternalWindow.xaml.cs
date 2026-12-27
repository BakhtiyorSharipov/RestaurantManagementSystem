using RestaurantManagementSystem.Operations.Core;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RestaurantManagementSystem.Manager;

public partial class ExternalWindow : Window
{
    private readonly string _root;
    private bool _busy;

    public ExternalWindow(string root)
    {
        _root = root;
        InitializeComponent();
        Loaded += async (_, _) => await Execute("Status");
        Closing += (_, e) => e.Cancel = _busy;
    }

    private async void Changed(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded) await Execute("Status");
    }

    private async void Run(object sender, RoutedEventArgs e) => await Execute((string)((Button)sender).Tag);

    private async Task Execute(string mode)
    {
        if (_busy || mode is not ("Configure" or "Disable" or "Copy" or "Verify" or "Status")) return;
        var offline = Slot.SelectedIndex == 1;
        var letter = Drives.SelectedItem?.ToString()?[..1] ?? "";
        if (mode == "Status")
        {
            Drives.ItemsSource = DriveInfo.GetDrives().Select(d => d.Name).ToArray();
            Hint.Text = offline ? "Once a week choose Copy latest, verify, safely eject and store separately." :
                "Requires the new backup kit and an enabled nightly task. Copy latest uses the newest verified local receipt.";
        }
        if (mode == "Configure" && letter.Length != 1) { Result.Text = "Choose the USB drive first."; return; }
        string? question = mode switch
        {
            "Configure" => $"Use {letter}: for {(offline ? "manual offline" : "nightly")} copies? Older copies beyond { (offline ? 4 : 14) } expire on successful copy. Switching drives leaves previous data in place.",
            "Disable" => "Disable this copy destination? Existing files stay on the drive.",
            "Copy" => $"Copy the newest receipted Production backup? Only the newest {(offline ? 4 : 14)} copies for this destination will be kept.",
            _ => null
        };
        if (question != null && MessageBox.Show(this, question, Title, MessageBoxButton.YesNo,
            MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        Controls.IsEnabled = false;
        _busy = true;
        Progress.Visibility = Visibility.Visible;
        Result.Foreground = Brushes.DarkSlateGray;
        Result.Text = "Checking backup storage…";
        try
        {
            var storage = _root.Equals(@"C:\RMS",StringComparison.OrdinalIgnoreCase) ? @"C:\RMS" : @"D:\RMS";
            // An upgrade can preserve a legacy PowerShell task which predates automatic USB support.
            if (!offline && mode == "Configure" && !ProductionTasks.SupportsNightlyCopies(_root))
            {
                Result.Text = "Check the installed nightly task. Manual offline copies remain available.";
                return;
            }
            var result = "";
            var site = new Restaurant(Deployment.Production,"0.0.0");
            await MaintenanceGate.RunAsync(site, _ =>
            {
                result = ExternalCopies.Windows(storage).Execute(mode, offline, letter);
                return Task.CompletedTask;
            });
            if (result.StartsWith("Unavailable")) Result.Foreground = Brushes.DarkRed;
            Result.Text = result;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Result.Text = "Could not complete the USB operation. Check the USB volume, backup checksums and maintenance status.";
        }
        finally { _busy = false; Controls.IsEnabled = true; Progress.Visibility = Visibility.Collapsed; }
    }
}