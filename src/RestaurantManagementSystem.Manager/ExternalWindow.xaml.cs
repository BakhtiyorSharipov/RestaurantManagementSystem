using System.Diagnostics;
using System.IO;
using System.Text;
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
            var policy = Encoding.UTF8.GetString(SetupKit.Resource("backup-policy.ps1"));
            if (_root.Equals(@"C:\RMS", StringComparison.OrdinalIgnoreCase)) policy = policy.Replace(@"D:\RMS", @"C:\RMS");
            var installed = Path.Combine(_root, "scripts", "nightly-backup.ps1");
            if (!offline && mode == "Configure" && (!File.Exists(installed) ||
                !File.ReadAllText(installed).Contains("Invoke-ExternalBackup -Mode Nightly")))
            {
                Result.Text = "This installation needs the newer nightly backup kit. Manual offline copies remain available.";
                return;
            }
            var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"))
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            info.Environment.Remove("PSModulePath");
            info.Environment["RMS_USB_MODE"] = mode;
            info.Environment["RMS_USB_OFFLINE"] = offline ? "1" : "0";
            info.Environment["RMS_USB_LETTER"] = letter;
            // Only the policy bundled with this Manager runs. No USB content is interpreted.
            foreach (var arg in new[] { "-NoProfile", "-NonInteractive", "-Command", """
                $ErrorActionPreference='Stop'
                . ([scriptblock]::Create([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String([Console]::ReadLine()))))
                $mutex=[Threading.Mutex]::new($false,'Global\RMS-deploy-restaurantmanagementsystem')
                if (!$mutex.WaitOne(0)) { throw 'Maintenance busy.' }
                try { Invoke-ExternalBackup -Mode $env:RMS_USB_MODE -Letter $env:RMS_USB_LETTER -Offline:($env:RMS_USB_OFFLINE -eq '1') }
                finally { $mutex.ReleaseMutex(); $mutex.Dispose() }
                """ }) info.ArgumentList.Add(arg);
            using var process = Process.Start(info) ?? throw new IOException();
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            await process.StandardInput.WriteLineAsync(Convert.ToBase64String(Encoding.UTF8.GetBytes(policy)));
            process.StandardInput.Close();
            await process.WaitForExitAsync();
            var error = await errors;
            var result = (await output).Trim();
            if (process.ExitCode != 0 || result.Length == 0)
            {
                Result.Foreground = Brushes.DarkRed;
                Result.Text = error.Contains("Maintenance busy") ? "Another maintenance operation is active. Try again later." :
                    error.Contains("separate USB volumes") ? "Use a different drive for the offline copy." :
                    error.Contains("No managed") ? "A completed nightly or pre-release backup is required." :
                    error.Contains("No copies") ? "Copy a backup first." :
                    "Unable to verify this operation. Check the configured USB drive, permissions, available space and receipt checksums. Preserve existing copies.";
                return;
            }
            if (result.StartsWith("Unavailable")) Result.Foreground = Brushes.DarkRed;
            Result.Text = result;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Result.Text = "Could not complete the USB operation. Check Windows PowerShell and drive access.";
        }
        finally { _busy = false; Controls.IsEnabled = true; Progress.Visibility = Visibility.Collapsed; }
    }
}