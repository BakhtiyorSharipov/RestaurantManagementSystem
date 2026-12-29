namespace RestaurantManagementSystem.Manager;

public partial class App : System.Windows.Application
{
    protected override async void OnStartup(System.Windows.StartupEventArgs e)
    {
        base.OnStartup(e);
        RestaurantManagementSystem.Manager.Core.DockerPaths.PrepareProcess();
        if (SignIn.Installed(Environment.ProcessPath) && typeof(App).Assembly.GetManifestResourceInfo("RMS-Windows.zip") != null)
        {
            try
            {
                RestaurantManagementSystem.Manager.Core.ManagerFiles.VerifyInstallation(
                    Environment.ProcessPath!);
            }
            catch (Exception error)
            {
                var issue = error switch
                {
                    System.IO.FileNotFoundException => "The Manager checksum file is missing.",
                    UnauthorizedAccessException => "Windows denied access to Manager files.",
                    System.IO.InvalidDataException => "Manager failed its file integrity check.",
                    _ => "Manager files could not be read."
                };
                System.Windows.MessageBox.Show(issue + " Check Windows for threats, then use Repair Manager in a verified RMS-Setup.exe. No maintenance was started.", "Restaurant System Manager");
                Shutdown(1);
                return;
            }
        }
        if (e.Args is ["--lan-firewall", ..])
        {
            try
            {
                if (!SignIn.Installed(Environment.ProcessPath)) throw new InvalidOperationException();
                RestaurantManagementSystem.Manager.Core.ManagerFiles.VerifyInstallation(Environment.ProcessPath!);
                NetworkWindow.ConfigureFirewall(e.Args);
                Shutdown(0);
            }
            catch { Shutdown(1); }
            return;
        }
        if (e.Args is ["--startup"])
        {
            if (!SignIn.Installed(Environment.ProcessPath) || await SignIn.CheckAsync(Environment.ProcessPath!))
            {
                Shutdown();
                return;
            }
            MainWindow = new MainWindow();
            MainWindow.Show();
            System.Windows.MessageBox.Show(MainWindow, SignIn.StartupProblem, "Restaurant startup");
            return;
        }
        if (e.Args is ["--check-package"])
        {
            // Offline CI check only. No extraction, network, Docker or Windows configuration.
            var step = "embedded kit";
            try
            {
                SetupKit.CheckPackage();
                step = "window initialization";
                _ = new SetupWindow();
                _ = new ManagerUpgrade(@"D:\RMS");
                _ = new NetworkWindow();
                // COM normalizes address strings differently across Windows versions.
                // Capture the exact properties sent to Windows without loading the firewall provider.
                step = "firewall policy";
                var fixture = new System.Dynamic.ExpandoObject();
                NetworkWindow.PopulateRule(new("192.168.9.41", "192.168.9.0/24", "Ethernet", true, 4), fixture);
                dynamic rule = fixture;
                if (rule.Protocol != 6 || rule.LocalPorts != "8080" || rule.Profiles != 2 ||
                    rule.Direction != 1 || rule.Action != 1 || rule.EdgeTraversal || !rule.Enabled ||
                    rule.LocalAddresses != "192.168.9.41" || rule.RemoteAddresses != "192.168.9.0/24" ||
                    ((object[])rule.Interfaces) is not ["Ethernet"])
                    throw new InvalidOperationException("Unexpected firewall policy.");
                step = "QR generation";
                _ = NetworkWindow.Generate("http://192.168.1.20:8080/kitchen");
                step = "startup simulation";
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
            catch (Exception error)
            {
                Console.Error.WriteLine($"Offline check failed during {step}: {error}");
                Shutdown(1);
            }
            return;
        }
        var setup = typeof(App).Assembly.GetManifestResourceInfo("RMS-Windows.zip") != null &&
            !SignIn.Installed(Environment.ProcessPath);
        if (setup)
        {
            var roots = new[] { @"C:\RMS", @"D:\RMS" }.Where(System.IO.Directory.Exists).ToArray();
            if (roots.Length > 1 || (roots.Length == 0 && (e.Args.Contains("--manager-only") || e.Args.Contains("--recovery"))))
            {
                System.Windows.MessageBox.Show("Cannot identify one existing installation on C or D. No changes made.", "Restaurant System Manager");
                Shutdown(1);
                return;
            }
            MainWindow = roots.Length == 1 ? new ManagerUpgrade(roots[0], e.Args.Contains("--manager-only")) : new SetupWindow();
        }
        else MainWindow = new MainWindow();
        MainWindow.Show();
    }
}
