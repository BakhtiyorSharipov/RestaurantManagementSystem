using RestaurantManagementSystem.Manager.Core;

namespace RestaurantManagementSystem.Manager;

public sealed partial class ReleasesViewModel
{
    private Version? _observed;
    public Dashboard Panel { get; private set; } = new();
    private string _activity = "Reading local services…";
    public string Activity
    {
        get => Updating ? Detail : _activity;
        private set => _activity = value;
    }
    public string LogText { get; private set; } = "Choose Read logs for recent deployment and service events.";
    public bool Maintaining { get; private set; }
    public bool Mutating { get; private set; }
    public bool Idle => !_busy;
    public bool Ready => Idle && _observed != null && _observed == _installed && !Panel.Pending;
    public bool CanBackup => Ready && Panel.Db == "Healthy";
    public bool CanRollback => CanBackup && Panel.Previous.Length > 0;
    public bool CanEnableImages => Ready && Panel.RetentionEnabled == false;
    public bool CanDisableImages => Ready && Panel.RetentionEnabled == true;
    public bool CanEnable => Ready && Panel.Schedule == "Disabled";
    public bool CanDisable => Ready && Panel.Schedule == "Enabled";
    // An interrupted update blocks every other action until it is finished or reverted.
    public bool Interrupted => Panel.Pending;
    public bool CanResolve => Idle && Panel.Pending;

    private void InvalidateDashboard()
    {
        Panel = new();
        _observed = null;
    }

    private async Task RefreshDashboardAsync()
    {
        ReadVersion();
        InvalidateDashboard();
        if (_installed is null)
        {
            Activity = "Installation unavailable. Check the folder and RMS_VERSION.";
            return;
        }
        Panel = await Maintenance.RunAsync(Root, Operation.Status, _installed, "");
        _observed = _installed;
        Activity = Panel.Pending ? "An update did not finish. Use Resolve interrupted update on Overview."
            : $"Checked {DateTime.Now:t}   ·   Production {_installed}";
    }

    internal async Task MaintainAsync(Operation action, string? secret = null)
    {
        if (_busy || _closed.IsCancellationRequested) return;
        var allowed = action switch
        {
            Operation.Status => true,
            Operation.Logs => _installed != null,
            Operation.Backup => CanBackup,
            Operation.Recover => Ready,
            Operation.Restart => Ready,
            Operation.Rollback => CanRollback,
            Operation.EnableImages => CanEnableImages,
            Operation.DisableImages => CanDisableImages,
            Operation.Enable => CanEnable,
            Operation.Disable => CanDisable,
            Operation.Resolve => CanResolve,
            Operation.ResetOwner => CanBackup,
            _ => false
        };
        if (!allowed) return;
        _busy = Maintaining = true;
        Mutating = action is not (Operation.Status or Operation.Logs);
        Activity = action switch
        {
            Operation.Backup => "Creating and validating the Production backup…",
            Operation.Recover => "Waiting for Docker, then checking the database, API and frontend…",
            Operation.Restart => "Restarting applications and checking health…",
            Operation.Rollback => "Checking rollback evidence and creating a backup…",
            Operation.Logs => "Reading recent events…",
            Operation.Status => "Checking services, backups and schedule…",
            Operation.Resolve => "Checking the interrupted update, the database and the saved backup…",
            Operation.ResetOwner => "Setting the new owner password…",
            _ => "Updating the scheduled task…"
        };
        Refresh();
        try
        {
            if (action == Operation.Status) await RefreshDashboardAsync();
            else
            {
                if (action == Operation.Rollback)
                {
                    _selected = null;
                    Badge = "NOT CHECKED";
                    Heading = "Check the release again";
                    Detail = "Refresh the release comparison after rollback.";
                    Refresh();
                }
                if (action == Operation.Recover && (await SignIn.WaitForDocker(Root, _installed!, false)).Pending)
                    throw new InvalidOperationException();
                var result = await Maintenance.RunAsync(Root, action, _installed!, Panel.Previous, secret);
                if (action == Operation.Logs)
                {
                    LogText = string.Join(Environment.NewLine, result.Events);
                    Activity = $"Events refreshed {DateTime.Now:t}";
                }
                else
                {
                    await RefreshDashboardAsync();
                    var message = result.Result switch
                    {
                        "Backup" => "Manual backup validated",
                        "Recover" => "Database, API and frontend verified",
                        "Restart" => "Applications restarted and healthy",
                        "EnableImages" => "Image retention enabled",
                        "DisableImages" => "Image retention disabled",
                        "Enable" => "Nightly backups enabled",
                        "Disable" => "Nightly backups disabled",
                        "Cancelled" => "Rollback cancelled",
                        "ResetOwner" => "Owner password changed. All devices were signed out. Sign in as admin with the new password",
                        "ResolveFinished" => "Interrupted update finished and verified",
                        "ResolveReverted" => "Interrupted update reverted. The previous version is running",
                        _ => "Rollback verified"
                    };
                    Activity = $"{message}   ·   {Activity}";
                }
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            InvalidateDashboard();
            ReadVersion();
            Activity = e is RecoveryProblem failure ? failure.Message : action == Operation.Recover ? e switch
            {
                System.IO.FileNotFoundException => "Docker Desktop or a Manager file was not found. Start Docker from the Windows Start menu and refresh.",
                TimeoutException => "Docker did not become ready within three minutes. Check Docker Desktop and refresh.",
                OperationCanceledException => "The health check timed out. Refresh Overview and check the Docker engine.",
                InvalidOperationException => "Recovery blocked. Check for a pending Production update.",
                _ => "Recovery failed. Refresh Overview and check stopped containers, image versions and maintenance locks."
            } : $"{action} could not be verified. Check Docker, installation files and Production records before retrying.";
            if (action == Operation.Logs) LogText = "Logs unavailable.";
        }
        finally { _busy = Maintaining = Mutating = false; Refresh(); }
    }
}
