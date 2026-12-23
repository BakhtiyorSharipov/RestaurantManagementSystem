using System.ComponentModel;
using System.IO;
using System.Windows.Input;
using RestaurantManagementSystem.Manager.Core;

namespace RestaurantManagementSystem.Manager;

public sealed class ReleasesViewModel : INotifyPropertyChanged
{
    private readonly ReleaseClient _client;
    private readonly CancellationToken _closed;
    private Version? _installed;
    private bool _busy;
    private bool _readError;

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
    public ICommand Check { get; }
    public string Local => _installed?.ToString() ?? (_readError ? "Unreadable" : "Unknown");
    public string Remote { get; private set; } = "—";
    public string Heading { get; private set; } = "Ready to check";
    public string Detail { get; private set; } = "Compare the local version with the latest release from GitHub. Checking does not install anything.";
    public string LastCheck { get; private set; } = "No check this session";
    public string Label => _busy ? "Checking…" : "Check for updates";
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
            Remote = result.Latest?.ToString() ?? "—";
            const string green = "#00694F", amber = "#995200", red = "#AE312C";
            (Badge, Tint, Heading, Detail) = result.State switch
            {
                ReleaseState.VerifiedNewer => ("VERIFIED", green, "A newer release is available", "Publisher and metadata verified. Schedule a manual update after closing."),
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
