using System.Windows;

namespace Rms.Staging;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args is ["--apply-update", var pid, var sha, var mode, var digest] && int.TryParse(pid, out var parent) &&
            mode is "interactive" or "scheduled")
        {
            Shutdown(Task.Run(() => ManagerUpdate.Apply(Environment.CurrentDirectory, parent, sha, mode == "interactive", digest)).GetAwaiter().GetResult());
            return;
        }
        if (e.Args is ["--verify-tasks", var directory])
        {
            var snapshot = new WindowsTasks(directory).Snapshot();
            Shutdown(snapshot.All(r => r.Native && r.Available && r.Warning == "") ? 0 : 2);
            return;
        }
        if (e.Args is ["--scheduled", ..])
        {
            Shutdown(Task.Run(() => ScheduledRunner.Run(e.Args)).GetAwaiter().GetResult());
            return;
        }
        var status = e.Args is ["--status", _];
        string root;
        if (status || e.Args is ["--root", _]) root = e.Args[1];
        else if (e.Args.Length == 0)
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Select the RMS development repository" };
            if (dialog.ShowDialog() != true) { Shutdown(); return; }
            root = dialog.FolderName;
        }
        else { Shutdown(2); return; }

        if (!Path.IsPathFullyQualified(root) || !File.Exists(Path.Combine(root,"RestaurantManagementSystem.sln"))
            || !File.Exists(Path.Combine(root,"docker-compose.staging.yml")))
        {
            if (!status) MessageBox.Show("Select the development repository containing docker-compose.staging.yml.");
            Shutdown(2);
            return;
        }
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if (status)
        {
            var rows = new WindowsTasks(root).Snapshot();
            foreach (var row in rows) Console.WriteLine($"{row.Job.Name} {row.State} {row.Details} {row.Warning}");
            Console.WriteLine(Task.Run(() => Dashboard.Read(root)).GetAwaiter().GetResult());
            Shutdown(rows.All(r => r.Available) ? 0 : 1);
            return;
        }
        new MainWindow(root).Show();
    }
}
