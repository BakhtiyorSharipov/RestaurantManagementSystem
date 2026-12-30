using System.Windows;

namespace Rms.Staging;

public partial class MainWindow
{
    private void ShowRunner()
    {
        var revision = ManagerUpdate.Revision(Environment.ProcessPath!);
        RunnerInfo.Text = $"Build {(BuildInfo.ValidSha(revision) ? revision[..8] : "local")}   ·   {Environment.ProcessPath}\n" +
            $"Scheduled deployment source   {DeploymentCheckout.Location(root)}";
        AutoManager.Content = ManagerUpdate.Automatic(root) ? "Turn off automatic updates" : "Turn on automatic updates";
    }

    private void AutomaticClick(object sender, RoutedEventArgs e)
    {
        if (busy) return;
        var enable = !ManagerUpdate.Automatic(root);
        if (enable && MessageBox.Show(this,
            "Allow the scheduled Staging poll to download new Manager builds from successful master CI and refresh all three native task pins? Existing times and enabled states will be preserved. Close the dashboard between checks.",
            "Automatic Manager updates", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;
        try { ManagerUpdate.OptIn(root, enable); ShowRunner(); }
        catch { Feedback.Text = "Cannot save Manager preferences. Check local folder permissions."; }
    }

    private async void ManagerCheck(object sender, RoutedEventArgs e)
    {
        if (busy) return;
        LockPanel();
        var handoff = false;
        try
        {
            var latest = await Operations.Latest();
            var current = Records.Read(Dashboard.Version(root));
            if (current.Pending || current.Commit == null)
                throw new InvalidDataException("Resolve the incomplete Staging release before updating Manager.");
            if (!latest.Ready || current.Blocks(latest))
                throw new InvalidDataException("Wait for a successful master build that has not been rolled back.");
            if (ManagerUpdate.Revision(Environment.ProcessPath!) == latest.Sha)
            {
                Feedback.Text = "Manager matches the latest successful master build.";
                return;
            }
            var rows = await Task.Run(tasks.Snapshot);
            if (rows.Any(r => !r.Native || !r.Available || r.Warning.Length != 0 || r.State.Contains("Running")))
                throw new InvalidDataException("Wait for idle jobs and resolve task warnings first.");
            var artifact = await Operations.Artifact(latest);
            if (MessageBox.Show(this, $"Update Manager to {latest.Sha[..8]} from CI run {latest.Run}?\n\n" +
                $"Archive SHA-256   {artifact.Hash}\n\nManager will close and reopen. The update saves the previous executable and task XML, refreshes the three native task pins and verifies the result. Existing timing and enabled states stay unchanged.",
                "Update Staging Manager", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            handoff = ManagerUpdate.Begin(root, latest, true, artifact.Hash);
        }
        catch (Exception error)
        {
            MessageBox.Show(this, error is InvalidDataException ? error.Message : ScheduleResult.Explain(error), "Manager update unavailable");
        }
        finally
        {
            if (handoff) { changing = false; Close(); }
            else await UnlockPanel();
        }
    }
}
