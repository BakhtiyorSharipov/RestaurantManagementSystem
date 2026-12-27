using System.ComponentModel;
using System.IO;
using System.Windows.Input;
using RestaurantManagementSystem.Manager.Core;

namespace RestaurantManagementSystem.Manager;

public sealed partial class ReleasesViewModel : INotifyPropertyChanged
{
    private readonly ReleaseClient _client;
    private readonly CancellationToken _closed;
    private Version? _installed;
    private bool _busy;
    private bool _readError;
    private ReleaseCheck? _selected;
    public bool Updating { get; private set; }
    public bool CanUpdate => !_busy && !Panel.Pending && _selected?.State == ReleaseState.VerifiedNewer;

    public ReleasesViewModel(ReleaseClient client, string root, CancellationToken closed)
    {
        _client = client;
        _closed = closed;
        Root = root;
        ReadVersion();
        Check = new CheckCommand(this);
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public string Root { get; }
    private string StorageRoot => Root.Equals(@"C:\RMS", StringComparison.OrdinalIgnoreCase) ? @"C:\RMS" : @"D:\RMS";
    public string BackupPath => StorageRoot + @"-Backups\Production";
    public ICommand Check { get; }
    public string Local => _installed?.ToString() ?? (_readError ? "Unreadable" : "Unknown");
    public string Remote { get; private set; } = "—";
    public string Heading { get; private set; } = "Ready to check";
    public string Detail { get; private set; } = "Compare the local version with the latest release from GitHub. Checking does not install anything.";
    public string LastCheck { get; private set; } = "No check this session";
    public string Label => Updating ? "Updating…" : _busy && !Maintaining ? "Checking…" : "Check for updates";
    public bool Busy => _busy;
    public string Badge { get; private set; } = "NOT CHECKED";
    public string Tint { get; private set; } = "#46576B";

    private void ReadVersion()
    {
        _readError = false;
        try { _installed = ReleasePolicy.InstalledVersion(Root); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _installed = null;
            _readError = true;
        }
    }

    private void Refresh()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
        CommandManager.InvalidateRequerySuggested();
    }

    private async Task CheckAsync()
    {
        if (_busy || _closed.IsCancellationRequested) return;
        _busy = true;
        _selected = null;
        ReadVersion();
        Remote = "—";
        Badge = "CHECKING";
        Tint = "#46576B";
        Heading = "Checking GitHub Releases";
        Detail = "Checking the published version and its signature. Local services will keep running.";
        Refresh();
        try
        {
            var result = await _client.CheckAsync(_installed, _closed);
            _selected = result;
            Remote = result.Latest?.ToString() ?? "—";
            const string green = "#00694F", amber = "#995200", red = "#AE312C";
            (Badge, Tint, Heading, Detail) = result.State switch
            {
                ReleaseState.VerifiedNewer => ("VERIFIED", green, "A newer release is available", "Update after closing. You’ll be asked to confirm after preflight checks."),
                ReleaseState.Current => ("VERIFIED", green, "You’re up to date", "The local version matches the latest signed release."),
                ReleaseState.NoInstallation => ("VERIFIED", green, "Local version unknown", "The release is verified. Check the installation folder before comparing versions."),
                ReleaseState.Older => ("OLDER", amber, "Local version is newer", "The published version is older. Downgrades are blocked."),
                ReleaseState.Unsigned => ("UNSIGNED", amber, "Publisher could not be verified", "This release has no signature. The Manager will not recommend it for installation."),
                ReleaseState.RateLimited => ("LIMITED", amber, "GitHub request limit reached", "Wait and try again later. Local operations are unaffected."),
                ReleaseState.Offline => ("OFFLINE", amber, "Couldn’t reach the release service", "Check the internet connection and try again. Local operations are unaffected."),
                ReleaseState.Unavailable => ("UNAVAILABLE", amber, "Release unavailable", "Check GitHub access and try again later."),
                _ => ("BLOCKED", red, "Release verification failed", "The release data or signature could not be validated. Do not install this release.")
            };
            LastCheck = $"Last checked {DateTime.Now:g}";
        }
        catch (OperationCanceledException) when (_closed.IsCancellationRequested) { }
        finally { _busy = false; Refresh(); }
    }

    public async Task UpdateAsync()
    {
        if (!CanUpdate || _installed is null || _selected is null || _closed.IsCancellationRequested) return;
        Updating = _busy = true;
        InvalidateDashboard();
        var selected = _selected;
        _selected = null;
        Badge = "IN PROGRESS";
        Tint = "#46576B";
        Heading = $"Production update  {_installed} → {Remote}";
        Detail = "Verifying the signature and release again…";
        Refresh();
        var progress = new Progress<string>(message =>
        {
            if (!Updating) return;
            Detail = message;
            Refresh();
        });
        var outcome = UpdateOutcome.Failed;
        try
        {
            outcome = await new ProductionUpdate(_client).RunAsync(Root, _installed, selected,
                new WindowsDeployer(progress, (from,to) => System.Windows.MessageBox.Show(
                    $"Update Production {from} to {to} at {Root}?\n\nStop taking orders first. This creates a backup, applies database migrations and restarts the applications.",
                    "Confirm Production update", System.Windows.MessageBoxButton.YesNo,
                    System.Windows.MessageBoxImage.Warning, System.Windows.MessageBoxResult.No) == System.Windows.MessageBoxResult.Yes).RunAsync);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Do not expose raw process errors or assume a failed launch was safe to retry.
        }
        ReadVersion();
        (Badge, Tint, Heading, Detail) = outcome switch
        {
            UpdateOutcome.Installed => ("VERIFIED", "#00694F", "Update complete", $"Production {Remote} passed health checks. Test the cashier and kitchen screens before reopening."),
            UpdateOutcome.Changed => ("BLOCKED", "#995200", "Check for updates again", "The local version changed or the same signed release could not be verified."),
            UpdateOutcome.Cancelled => ("CANCELLED", "#46576B", "Update cancelled", "No changes were applied. Check again when ready."),
            UpdateOutcome.RolledBack => ("ROLLED BACK", "#995200", "Previous applications restored", $@"Review {StorageRoot}-Logs\Production and verify services before retrying. The database was not restored."),
            _ => ("STOPPED", "#AE312C", "Update could not be confirmed", $@"Check Docker, disk space and the installation files. Inspect {StorageRoot}-Logs\Production for a pending release before retrying.")
        };
        Updating = _busy = false;
        Refresh();
        await MaintainAsync(Operation.Status);
    }

    private sealed class CheckCommand(ReleasesViewModel owner) : ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add => CommandManager.RequerySuggested += value;
            remove => CommandManager.RequerySuggested -= value;
        }
        public bool CanExecute(object? parameter) => !owner._busy;
        public async void Execute(object? parameter) => await owner.CheckAsync();
    }
}
