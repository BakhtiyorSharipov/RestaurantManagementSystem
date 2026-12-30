using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using RestaurantManagementSystem.Operations.Core;

namespace Rms.Staging;

public partial class MainWindow
{
    private BuildInfo? build;
    private Records? records;
    private string current = "";
    private bool checking;
    private readonly Stopwatch elapsed = new();
    private readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private string stage = "";

    private void Tick(object? sender, EventArgs e) =>
        Activity.Text = $"{stage}   ·   {elapsed.Elapsed:hh\\:mm\\:ss}";

    private async void CheckCi(object sender, RoutedEventArgs e)
    {
        if (checking || changing) return;
        checking = true;
        CiButton.IsEnabled = false;
        CiText.Text = "Checking master…";
        build = null;
        UpdateButtons();
        try { build = await Operations.Latest(); }
        catch (Exception) { CiText.Text = "GitHub unavailable. Check connectivity or API rate limits and retry."; }
        finally
        {
            checking = false;
            CiButton.IsEnabled = true;
            checkedAt = DateTime.Now;
            UpdateButtons();
        }
    }

    private DateTime checkedAt;

    private void UpdateButtons()
    {
        var rejected = records?.Blocks(build) == true;
        if (build != null)
        {
            var match = rejected ? "rolled back" : records?.Commit == build.Sha ? "deployed" : "different from local receipt";
            CiText.Text = $"master   {build.Sha[..8]}    ·    CI {build.Status}    ·    {match}    ·    checked {checkedAt:T}";
        }
        RunLink.IsEnabled = build?.Run > 0;
        var ready = records is { Pending:false } && OperationsPolicy.Version(current) && !scheduled;
        Deploy.IsEnabled = ready && !rejected && build is { Ready:true } && build.Sha != records?.Commit;
        Rollback.IsEnabled = ready && records?.Previous != null;
        Promote.IsEnabled = ready && !rejected && build is { Ready:true } && build.Sha == records?.Commit;
        Rollback.Content = records?.Previous is string target ? $"Roll back to {target}" : "Roll back";
        Eligibility.Text = scheduled ? "Scheduled update running. See recent Staging events." :
            records?.Pending == true ? "Incomplete release. Inspect pending.json before continuing." :
            !OperationsPolicy.Version(current) ? "Check RMS_VERSION in .env.staging." :
            rejected ? "This master commit was rolled back. Merge a different commit and wait for CI to pass before deploying again." :
            records?.Previous == null ? "No compatible rollback receipt for this version." :
            "Rolling back prevents Manager and automatic deployment from reinstalling this commit. A different master commit must pass CI.";
    }

    private bool scheduled;
    private async Task LoadRecords()
    {
        if (!checking && DateTime.Now - checkedAt >= TimeSpan.FromMinutes(10))
            CheckCi(this,new RoutedEventArgs());
        current = Dashboard.Version(root);
        records = await Task.Run(() => Records.Read(current));
        History.Text = records.History;
        if (Events.Text.ReplaceLineEndings("\n") != records.Events) { Events.Text = records.Events; Events.ScrollToEnd(); }
        scheduled = rows.Any(r => r.Job.Id == Job.Staging && r.State.Contains("Running"));
        timer.Interval = TimeSpan.FromSeconds(scheduled ? 4 : 30);
        if (scheduled)
        {
            var started = await Task.Run(() => tasks.StagingStart());
            if (started != null)
            {
                stage = "Scheduled update started " + started.Value.ToString("T");
                var last = records.Events.Split('\n').Last();
                var detail = last.StartsWith(started.Value.ToString("yyyy-MM-dd HH:mm")) ? last : "Waiting for progress";
                Activity.Text = $"{stage}   ·   {(DateTime.Now-started.Value):hh\\:mm\\:ss}   ·   {detail}";
            }
        }
        else if (stage.StartsWith("Scheduled")) { Activity.Text = "Scheduled check finished. See last result below."; stage = ""; }
        UpdateButtons();
    }

    private void OpenCi(object sender,RoutedEventArgs e)
    {
        if (build?.Run is not long id || id <= 0) return;
        try { Process.Start(new ProcessStartInfo($"https://github.com/{BuildInfo.Repo}/actions/runs/{id}") { UseShellExecute=true }); }
        catch { CiText.Text = "Could not open the browser."; }
    }

    private async void DeployClick(object sender,RoutedEventArgs e)
    {
        if (Deploy.IsEnabled && build is { Ready:true }) await Execute(null);
    }

    private async void RollbackClick(object sender,RoutedEventArgs e)
    {
        if (Rollback.IsEnabled && records?.Previous is string target) await Execute(target);
    }

    // Read-only. Changes nothing locally and never contacts a restaurant.
    private async void PromoteClick(object sender, RoutedEventArgs e)
    {
        if (busy || !Promote.IsEnabled) return;
        LockPanel();
        try
        {
            var latest = await Operations.Latest();
            var checkout = DeploymentCheckout.Location(root);
            if (!Directory.Exists(checkout)) checkout = root;
            var version = current;
            var line = await Task.Run(() =>
                Operations.Create(root, version, _ => { }).PromotionLine(latest, checkout, DeploymentCheckout.Head(checkout)));
            Clipboard.SetText(line);
            var prompt = $"Staging {version} is ready to promote. This line is copied to the clipboard.\n\n{line}\n\n" +
                "Before merging the release PR, test login, orders, payment, kitchen and hall views, uploads and backups, " +
                "and compare both image digests with this line.\n\nOpen the pre-filled production PR in the browser?";
            if (MessageBox.Show(this, prompt, "Prepare Production release", MessageBoxButton.YesNo,
                MessageBoxImage.Information, MessageBoxResult.No) == MessageBoxResult.Yes)
                Process.Start(new ProcessStartInfo(ReleasePromotion.PullRequestUrl(version, line)) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex is InvalidDataException ? ex.Message :
                ex is System.Net.Http.HttpRequestException or TaskCanceledException ? "GitHub unavailable. Try again later." :
                "Release check stopped. Review Docker, the checkout and Staging logs.", "Prepare Production release");
        }
        finally { await UnlockPanel(); }
    }

    private void LockPanel()
    {
        busy = changing = true;
        CarePanel.IsEnabled = Actions.IsEnabled = Controls.IsEnabled = RefreshButton.IsEnabled = CiButton.IsEnabled = false;
    }

    private async Task UnlockPanel()
    {
        busy = changing = false;
        CiButton.IsEnabled = !checking;
        await RefreshAsync();
    }

    private void HistoryClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not Row row) return;
        try
        {
            var history = RunHistory.Read(RunHistory.DirectoryPath, row.Job.Id);
            MessageBox.Show(this, $"{row.Details}\n\nRecent native runs (local time)\n{history}", row.Job.Title);
        }
        catch { MessageBox.Show(this, "Cannot read local history. Check Windows Task Scheduler.", row.Job.Title); }
    }

    private async void NativeClick(object sender, RoutedEventArgs e)
    {
        if (busy || ((FrameworkElement)sender).DataContext is not Row row || !row.CanMigrate) return;
        LockPanel();
        try
        {
            var options = NativeDefinition.Defaults(row.Job.Id);
            if (row.Missing && row.Job.Id != Job.Staging)
            {
                var backup = row.Job.Id == Job.Backup;
                var question = backup
                    ? "Rotate expired Production and Staging backups after a successful nightly backup?\n\nYes enables rotation. No keeps all backups."
                    : "Include Staging in image retention?\n\nYes covers both environments. No covers Production only.";
                var answer = MessageBox.Show(this, question, row.Job.Title, MessageBoxButton.YesNoCancel,
                    MessageBoxImage.Question, MessageBoxResult.Cancel);
                if (answer == MessageBoxResult.Cancel) return;
                options = backup ? (answer == MessageBoxResult.Yes ? "02:00-Rotate" : "02:00-Keep")
                    : (answer == MessageBoxResult.Yes ? "Both" : "Production");
            }
            var plan = await Task.Run(() => tasks.PreviewNative(row, options));
            var timing = row.Trigger == TriggerRepair.Enable ? "Enable existing trigger and preserve timing" :
                row.Missing || row.Trigger == TriggerRepair.Create ? NativeDefinition.Timing(plan.Id, plan.Options) : "Preserve existing timing";
            var change = row.Missing ? "Create" : row.Native ? "Repair" : "Migrate";
            var message = $"{change} {row.Job.Name}? It will stay paused.\n{timing}\n\n" +
                $"Runner: {Environment.ProcessPath}\nRepository: {root}\nOptions: {plan.Options}\nPin: {plan.Pin}\n\n" +
                (row.Missing ? "" : "The previous definition will be saved in %LOCALAPPDATA%\\RMS\\TaskHistory. ") +
                "Keep this executable here. Enable separately when ready. Rotation removes expired backups. Image retention removes unused old tags.";
            if (MessageBox.Show(this, message, "Review native task", MessageBoxButton.YesNo,
                MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            await Task.Run(() => tasks.Migrate(row, plan));
            Feedback.Text = row.Job.Title + " verified and paused.";
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Check native task registration"); }
        finally { await UnlockPanel(); }
    }

    private async void ReviewClick(object sender, RoutedEventArgs e)
    {
        if (busy || ((FrameworkElement)sender).DataContext is not Row row || !row.CanReview) return;
        LockPanel();
        try
        {
            var review = await Task.Run(() => tasks.Preview(row));
            var prompt = $"Refresh only {row.Job.Name} in {root}?\n\n{string.Join("\n",review.Changes)}\n\n" +
                $"Keep current timing and {row.State} state. Enabled tasks may run when due. Approve only reviewed changes.";
            if (MessageBox.Show(this,prompt,"Refresh approved hashes",MessageBoxButton.YesNo,
                MessageBoxImage.Warning,MessageBoxResult.No) != MessageBoxResult.Yes) return;
            await Task.Run(() => tasks.Approve(review));
            Feedback.Text = row.Job.Title + " hashes refreshed and verified.";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this,ex is InvalidDataException ? ex.Message : "Inspect task permissions and master files. Refresh to verify state.",
                "Hash refresh incomplete");
        }
        finally { await UnlockPanel(); }
    }

    private async Task Execute(string? target)
    {
        if (busy) return;
        LockPanel();
        Live.Clear();
        Live.Visibility = Working.Visibility = Visibility.Visible;
        Working.IsIndeterminate = true;
        stage = "Checking Staging";
        elapsed.Restart();
        clock.Start();
        Tick(null,EventArgs.Empty);
        var lines = new Queue<string>();
        IProgress<string> progress = new Progress<string>(line =>
        {
            if (lines.Count == 60) lines.Dequeue();
            lines.Enqueue(line);
            Live.Text = string.Join("\n",lines);
            Live.ScrollToEnd();
        });
        var result = "Cancelled";
        try
        {
            async Task VerifyBuild()
            {
                if (target == null && (build is not { Ready:true } || build != await Operations.Latest()))
                    throw new InvalidDataException("Master or CI changed. Check GitHub again.");
            }
            await VerifyBuild();
            var operation=Operations.Create(root,current,progress.Report);
            var candidate=build;
            var approval=await Task.Run(()=>operation.ReleaseAsync(target,candidate,null,Operations.Latest));
            var prompt = target == null ?
                $"Deploy the latest successful master to Staging? Current candidate {build!.Sha[..8]}.\n\nThe updater resolves master again, backs up, migrates and switches services. Review expired tags separately." :
                records!.RollbackWarning(current, target);
            if (MessageBox.Show(this,prompt+"\n\nAllow brief downtime. Keep Manager open.","Confirm Staging operation",
                MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No) != MessageBoxResult.Yes) return;
            await VerifyBuild();
            stage = target == null ? "Deploying Staging" : "Rolling back Staging";
            await Task.Run(()=>operation.ReleaseAsync(target,candidate,approval,Operations.Latest));
            result = "Check complete · see result below";
        }
        catch (Exception ex)
        {
            result = ex is InvalidDataException ? ex.Message : ex is System.Net.Http.HttpRequestException or TaskCanceledException ?
                "GitHub check failed. Try again later." : $"Operation stopped ({ex.GetType().Name}). Review the repository and Staging logs.";
        }
        finally
        {
            elapsed.Stop();
            clock.Stop();
            Working.IsIndeterminate = false;
            Working.Visibility = Visibility.Collapsed;
            Activity.Text = $"{result}   ·   {elapsed.Elapsed:hh\\:mm\\:ss}";
            await UnlockPanel();
        }
    }
}
