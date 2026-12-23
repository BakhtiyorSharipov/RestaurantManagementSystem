namespace RestaurantManagementSystem.Manager;

public partial class App : System.Windows.Application
{
    protected override void OnStartup(System.Windows.StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args is ["--check-package"])
        {
            // Offline CI check only. No extraction, network, Docker or Windows configuration.
            try
            {
                SetupKit.CheckPackage();
                _ = new SetupWindow();
                Shutdown(0);
            }
            catch { Shutdown(1); }
            return;
        }
        var setup = typeof(App).Assembly.GetManifestResourceInfo("RMS-Windows.zip") != null &&
            !string.Equals(System.IO.Path.GetFileName(Environment.ProcessPath), "RMS-Manager.exe", StringComparison.OrdinalIgnoreCase);
        MainWindow = setup ? new SetupWindow() : new MainWindow();
        MainWindow.Show();
    }
}
