using System.Windows;
using System.Windows.Threading;

namespace Rms.Staging;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(30) };
    private readonly WindowsTasks tasks;
    private readonly string root;
    private Row[] rows = [];
    private bool busy, changing;

    public MainWindow(string root)
    {
        InitializeComponent();
        this.root = RootLabel.Text = root;
        ShowRunner();
        tasks = new(root);
        Loaded += RefreshClick;
        Loaded += CheckCi;
        clock.Tick += Tick;
        timer.Tick += async (_,_) => await RefreshAsync();
        Closing += (_,e) => e.Cancel = changing;
        Closed += (_,_) => { timer.Stop(); clock.Stop(); };
        timer.Start();
    }

    private async void RefreshClick(object sender, RoutedEventArgs e) => await RefreshAsync();

    private async Task RefreshAsync()
    {
        if (busy) return;
        busy = true;
        Actions.IsEnabled = Controls.IsEnabled = RefreshButton.IsEnabled = false;
        Footer.Text = "Checking local schedules and Staging…";
        try
        {
            var health = Task.Run(() => Dashboard.Read(root));
            rows = await Task.Run(tasks.Snapshot);
            Rows.ItemsSource = rows;
            Pause.IsEnabled = rows.All(r => r.Available) && rows.Any(r => r.Enabled);
            Enable.IsEnabled = rows.All(r => r.CanToggle) && rows.Any(r => !r.Enabled);
            var status = await health;
            Release.Text = status.Release;
            Health.DataContext = status;
            await LoadRecords();
            await LoadSupport();
            Actions.IsEnabled = Controls.IsEnabled = true;
            Footer.Text = $"Checked {DateTime.Now:T}    ·    Local refresh every {timer.Interval.TotalSeconds:0}s    ·    Local times";
        }
        catch (Exception) { Footer.Text = "Refresh failed. Check repository access and refresh again."; }
        finally { busy = false; CarePanel.IsEnabled = RefreshButton.IsEnabled = true; }
    }

    private async void EnableClick(object sender, RoutedEventArgs e) => await Confirm(rows,true);
    private async void PauseClick(object sender, RoutedEventArgs e) => await Confirm(rows,false);
    private async void ToggleClick(object sender, RoutedEventArgs e)
    {
        var row = (Row)((FrameworkElement)sender).DataContext;
        await Confirm([row],!row.Enabled);
    }

    private async Task Confirm(Row[] targets, bool enable)
    {
        if (busy) return;
        busy = true;
        var names = string.Join("\n",targets.Where(r => r.Enabled != enable).Select(r => "• " + r.Job.Title));
        var effect = enable ? "Missed runs may start immediately. Staging may deploy and retention may delete old images if enabled." :
            "Running work continues. Paused schedules stay off until manually enabled.";
        if (!enable && targets.Any(r => r.Job.Id == Job.Backup && r.Enabled))
            effect += "\nProduction will miss scheduled backups while paused.";
        var title = enable ? "Enable schedules" : "Pause schedules";
        if (MessageBox.Show(this,$"{title} on this PC?\n\n{names}\n\n{effect}",title,
            MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No) != MessageBoxResult.Yes)
        {
            busy = false;
            return;
        }
        changing = true;
        Actions.IsEnabled = Controls.IsEnabled = RefreshButton.IsEnabled = false;
        try
        {
            await Task.Run(() => tasks.Change(targets,enable));
            Feedback.Text = enable ? "Selected schedules enabled." : "Selected schedules paused.";
        }
        catch (Exception)
        {
            Feedback.Text = "Change failed. Check each refreshed state before retrying. Verify task permissions and approved files.";
        }
        finally { changing = busy = false; }
        await RefreshAsync();
    }
}
