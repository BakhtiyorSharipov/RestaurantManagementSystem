using RestaurantManagementSystem.Operations.Core;
using System.Windows;
using System.Windows.Controls;
using RestaurantManagementSystem.Manager.Core;

namespace Rms.Staging;

public partial class MainWindow
{
    private DeploymentRun[] recent = [];
    private bool supportBusy;
    private string? matchingBackup;
    private bool loadingCopies;

    private async Task LoadSupport()
    {
        try
        {
            recent = await Task.Run(() => DeploymentRun.Recent(scheduled));
            FilterRuns();
            var latest = recent.FirstOrDefault();
            RunSummary.Text = $"{recent.Length} recent checks    ·    {recent.Count(r=>r.Outcome=="Deployed")} deployed    ·    {recent.Count(r=>r.Outcome is "Failed" or "Review log")} need review";
            LatestRun.Text = latest == null ? "No recent Staging checks" : $"Last check    {latest.Label}";
        }
        catch (Exception) { RunSummary.Text = "Cannot read Staging transcripts."; }
        try
        {
            var selected = (Copies.SelectedItem as BackupItem)?.Id;
            var items = await Task.Run(() => MaintenancePolicy.List());
            loadingCopies = true;
            Copies.ItemsSource = items;
            Copies.SelectedItem = items.FirstOrDefault(i => i.Id == selected) ?? items.FirstOrDefault();
            loadingCopies = false;
            CheckSelection();
            CopySummary.Text = $"{items.Length} backups    ·    {items.Sum(i => i.Size)/1048576d:N2} MiB    ·    {MaintenancePolicy.Folder}";
        }
        catch (Exception) { loadingCopies = false; Copies.ItemsSource = null; CopySummary.Text = "Unable to read backup folder."; }
        Disk.Text = string.Join("     ·     ",new[]{@"C:\",@"D:\"}.Select(path =>
        {
            try { return $"{path}  {new DriveInfo(path).AvailableFreeSpace/1073741824d:N1} GiB free"; }
            catch (Exception) { return path+" unavailable"; }
        }));
        CareButtons.IsEnabled = !scheduled && records?.Pending == false && OperationsPolicy.Version(current);
        StartDesktop.IsEnabled = !scheduled && Health.DataContext is Dashboard { Docker:"Unavailable" };
    }

    private void FilterRuns()
    {
        var selected = (RunList.SelectedItem as DeploymentRun)?.Started;
        var list = recent.Where(r => RunFilter.SelectedIndex switch
        {
            1 => r.Outcome is "Deployed" or "Rolled back",
            2 => r.Outcome is "Failed" or "Review log",
            _ => true
        }).ToArray();
        RunList.ItemsSource = list;
        RunList.SelectedItem = list.FirstOrDefault(r=>r.Started == selected && r.Outcome!="Running") ?? list.FirstOrDefault();
    }

    private void FilterChanged(object sender,SelectionChangedEventArgs e)
    {
        if (IsLoaded) FilterRuns();
    }

    private void RunChanged(object sender,SelectionChangedEventArgs e)
    {
        if (RunList.SelectedItem is not DeploymentRun run) { RunDetail.Text = "No matching runs."; return; }
        RunDetail.Text = $"{run.Label}    ·    Last step {run.Steps}\n\n{run.Detail}";
        RunDetail.ScrollToEnd();
    }

    private void CopyChanged(object sender,SelectionChangedEventArgs e)
    {
        if (!loadingCopies && FindSandbox != null) CheckSelection();
    }

    private void CheckSelection()
    {
        var item = Copies.SelectedItem as BackupItem;
        TestCopy.IsEnabled = FindSandbox.IsEnabled = item?.Complete == true;
        if (matchingBackup != item?.Id || item?.Complete != true)
        {
            matchingBackup = null;
            Sandboxes.ItemsSource = null;
            RemoveSandbox.IsEnabled = false;
        }
    }

    private void SandboxChanged(object sender,SelectionChangedEventArgs e)
    {
        if (RemoveSandbox != null)
            RemoveSandbox.IsEnabled = MaintenancePolicy.ValidSandbox(Sandboxes.SelectedItem as string);
    }

    private async void DesktopClick(object sender,RoutedEventArgs e)
    {
        if (busy || supportBusy) return;
        if (DockerPaths.Current().Desktop is not string exe) { CareStatus.Text = "Docker Desktop executable missing."; return; }
        LockPanel();
        try
        {
            if (MessageBox.Show(this,"Starting Docker Desktop may resume Production and other projects under their restart policies. Start Docker Desktop?",
                "Start Docker Desktop",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No) != MessageBoxResult.Yes) return;
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe){UseShellExecute=false});
            CareStatus.Text = "Docker Desktop requested. Wait for the engine, then refresh before recovering services.";
        }
        catch { CareStatus.Text = "Could not launch Docker Desktop."; }
        finally { await UnlockPanel(); }
    }

    private async void CareClick(object sender,RoutedEventArgs e)
    {
        if (busy || supportBusy || sender is not Button { Tag:string name } || !Enum.TryParse<Care>(name,out var action)) return;
        var sandbox = action == Care.RemoveSandbox ? Sandboxes.SelectedItem as string : null;
        var keep = action == Care.Verify && KeepSandbox.IsChecked == true;
        var id = action is Care.Verify or Care.Sandboxes or Care.RemoveSandbox ? (Copies.SelectedItem as BackupItem)?.Id : null;
        var title = MaintenancePolicy.Title(action);
        LockPanel();
        supportBusy = true;
        CareStatus.Text = title + " · Checking…";
        CareLog.Clear();
        CareProgress.IsIndeterminate = true;
        var time = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            string? failure = null;
            var preview = new List<string>();
            var progress = new Progress<string>(line =>
            {
                CareLog.AppendText(line+"\n");
                CareLog.ScrollToEnd();
            });
            async Task Run(string? token)
            {
                await Task.Run(async () =>
                {
                    if (action is Care.Inspect or Care.Recover or Care.Restart)
                    {
                        var cli = DockerPaths.Current().Cli ?? throw new InvalidDataException("Docker CLI unavailable.");
                        void Report(string value)
                        {
                            if (token == null) preview.Add(value);
                            if (!value.StartsWith("Review ")) ((IProgress<string>)progress).Report(value);
                        }
                        if (action == Care.Inspect)
                        {
                            const string host = "--host=npipe:////./pipe/dockerDesktopLinuxEngine";
                            var usage = await Dashboard.DockerQuery(cli,host,"system","df","--format","{{.Type}}|{{.Size}}|{{.Reclaimable}}");
                            var images = await Dashboard.DockerQuery(cli,host,"image","ls","--format","{{.Repository}}:{{.Tag}}|{{.Size}}|{{.ID}}");
                            var drives = new[]{Environment.SystemDirectory,root,MaintenancePolicy.Folder}
                                .Select(path => Path.GetPathRoot(path)!).Distinct(StringComparer.OrdinalIgnoreCase)
                                .Select(path => (path,new DriveInfo(path).AvailableFreeSpace));
                            foreach (var line in NativeCare.Storage(usage,images,drives)) Report(line);
                            return;
                        }
                        void Check()
                        {
                            if (File.Exists(@"D:\RMS-Logs\Staging\pending.json") || Dashboard.Version(root) != current)
                                throw new InvalidDataException("Deployment pending or version changed. Refresh first.");
                        }
                        await NativeCare.Run(root,current,action,token,new DesktopProbes(cli),Check,Report);
                        return;
                    }
                    OperationsPolicy.CheckScripts(root);
                    foreach (var script in new[]{"staging-maintenance","restore","staging-retention","image-retention"})
                        OperationsPolicy.VerifiedHash(root,"scripts/"+script+".ps1");
                    if (Dashboard.Version(root) != current) throw new InvalidDataException("Version changed. Refresh first.");
                    var args = MaintenancePolicy.Command(action,id,token,sandbox,keep);
                    try { await Operations.Shell(root,args,line =>
                    {
                        if (!line.StartsWith("RMS|",StringComparison.Ordinal) || line.Length > 380) return;
                        var value = line[4..];
                        if (value.StartsWith("Stopped. ")) failure = value;
                        if (token != null && value.StartsWith("Plan ")) return;
                        if (token == null) { lock (preview) preview.Add(value); }
                        if (!value.StartsWith("Review ")) ((IProgress<string>)progress).Report(value);
                    }); }
                    catch (InvalidDataException) when (failure != null) { throw new InvalidDataException(failure); }
                });
            }
            if (action == Care.Sandboxes) Sandboxes.ItemsSource = null;
            await Run(null);
            if (action == Care.Sandboxes)
            {
                var matches = preview.Where(s=>s.StartsWith("Match ")).Select(s=>s[6..])
                    .Where(MaintenancePolicy.ValidSandbox).Distinct().ToArray();
                matchingBackup = id;
                Sandboxes.ItemsSource = matches;
                if (matches.Length == 1) Sandboxes.SelectedIndex = 0;
                CareStatus.Text = $"{matches.Length} verified sandbox(es) for {id}.";
                return;
            }
            if (action == Care.Inspect)
            {
                Storage.Text = preview.Count == 0 ? "No inventory returned." : string.Join("\n",preview);
                CareStatus.Text = $"Storage checked at {DateTime.Now:T}";
                return;
            }
            var entries = preview.Where(s => s.StartsWith("Plan ")).Select(s=>s[5..]).ToArray();
            if (entries.Length == 0) { CareStatus.Text = "No eligible changes."; return; }
            var approval = preview.Single(line => line.StartsWith("Review "))[7..];
            var caution = action switch
            {
                Care.Images => "Only the listed Staging tags will be removed. Shared layers can remain.",
                Care.Backups => "These managed backup folders will be permanently removed.",
                Care.RemoveSandbox => $"Permanently remove this offline container and both test volumes matching {id}? The backup files stay in place.",
                Care.Verify => "An unsuccessful test can leave sandbox resources for inspection.",
                _ => "Only Staging services are targeted."
            };
            CareStatus.Text = "Review the proposed changes.";
            if (!ConfirmPlan(title,caution,entries)) { CareStatus.Text = "Cancelled. No changes."; return; }
            CareStatus.Text = title + " · Running…";
            await Run(approval);
            CareStatus.Text = $"{title} completed in {time.Elapsed.TotalSeconds:N1}s";
            if (action is Care.RemoveSandbox or Care.Verify)
            {
                Sandboxes.ItemsSource = null;
                matchingBackup = null;
                if (keep) CareStatus.Text += " · Use Find matching sandboxes to inspect.";
            }
            if (action == Care.Images) Storage.Text = "Cleanup completed. Scan again for updated totals.";
        }
        catch (Exception ex)
        {
            CareStatus.Text = ex is OperationFailure failure ? $"Staging check failed ({failure.Reason}). Refresh and verify Docker and the selected checkout." : ex is InvalidDataException ? ex.Message : "Maintenance failed. Check Docker, the checkout and Staging logs.";
        }
        finally
        {
            CareProgress.IsIndeterminate = false;
            supportBusy = false;
            await UnlockPanel();
        }
    }

    private bool ConfirmPlan(string title,string warning,string[] entries)
    {
        var panel = new DockPanel { Margin=new Thickness(18) };
        var dialog = new Window { Owner=this,Title=title,Content=panel,Width=590,Height=370,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false };
        var buttons = new StackPanel { Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right };
        var accept = new Button { Content=title };
        accept.Click += (_,_) => dialog.DialogResult = true;
        buttons.Children.Add(accept);
        buttons.Children.Add(new Button { Content="Cancel",IsCancel=true,IsDefault=true });
        DockPanel.SetDock(buttons,Dock.Bottom);
        panel.Children.Add(buttons);
        var note = new TextBlock { Text=warning,TextWrapping=TextWrapping.Wrap };
        DockPanel.SetDock(note,Dock.Top);
        panel.Children.Add(note);
        panel.Children.Add(new TextBox { Text=string.Join("\n",entries),Margin=new Thickness(0,12,0,12),
            IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto });
        return dialog.ShowDialog() == true;
    }
}
