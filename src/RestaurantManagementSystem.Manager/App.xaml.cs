namespace RestaurantManagementSystem.Manager;

public partial class App : System.Windows.Application
{
    protected override async void OnStartup(System.Windows.StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args is ["--startup"])
        {
            if (!SignIn.Installed(Environment.ProcessPath) || await SignIn.CheckAsync(Environment.ProcessPath!))
            {
                Shutdown();
                return;
            }
            MainWindow = new MainWindow();
            MainWindow.Show();
            System.Windows.MessageBox.Show(MainWindow, "Startup could not confirm all services. Check Docker Desktop and refresh the dashboard. Use Recover services if a service is stopped. Leave pending releases for administrator review.", "Restaurant startup");
            return;
        }
        if (e.Args is ["--check-package"])
        {
            // Offline CI check only. No extraction, network, Docker or Windows configuration.
            try
            {
                SetupKit.CheckPackage();
                _ = new SetupWindow();
                _ = new NetworkWindow();
                _ = NetworkWindow.Generate("http://192.168.1.20:8080/kitchen");
                var offline = new Dashboard { Docker = "Offline" };
                var starting = new Dashboard { Docker = "Running", Api = "Starting" };
                var ready = starting with { Api = "Healthy", Db = "Healthy", Client = "Healthy" };
                var states = new Queue<Dashboard>([offline, offline, starting, ready, offline with { Pending = true }, starting]);
                var launches = 0;
                Task<Dashboard> Simulate(bool check) => SignIn.PollAsync(() => Task.FromResult(states.Dequeue()),
                    check, () => launches++, () => Task.CompletedTask);
                if (await Simulate(true) != ready || !(await Simulate(true)).Pending ||
                    await Simulate(false) != starting || launches != 1 || states.Count != 0)
                    throw new InvalidOperationException();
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
