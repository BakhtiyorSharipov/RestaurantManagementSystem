using RestaurantManagementSystem.Operations.Core;
using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using RestaurantManagementSystem.Manager.Core;

namespace RestaurantManagementSystem.Manager;

internal static class SignIn
{
    internal static bool Installed(string? path) =>
        string.Equals(path, @"C:\RMS\Manager\RMS-Manager.exe", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(path, @"D:\RMS\Manager\RMS-Manager.exe", StringComparison.OrdinalIgnoreCase);

    internal static bool Registered(string path) =>
        AgentRegistration.Read(path) is StartupMode.Agent or StartupMode.Legacy;

    internal static bool Configure(string path, bool enable)
    {
        try
        {
            if (!Installed(path)) return false;
            using var key = Registry.CurrentUser.CreateSubKey(AgentRegistration.Key);
            var mode = AgentRegistration.Classify(path, key.GetValue(AgentRegistration.Name));
            if (mode == StartupMode.Conflict) return false;
            if (enable)
            {
                ManagerFiles.VerifyInstallation(path);
                var agent = AgentRegistration.PathFor(path);
                ManagerFiles.VerifyInstallation(agent);
                using var file = File.OpenRead(agent);
                if (!System.Security.Cryptography.SHA256.HashData(file).SequenceEqual(
                    System.Security.Cryptography.SHA256.HashData(SetupKit.AgentBytes()))) return false;
                key.SetValue(AgentRegistration.Name, AgentRegistration.Command(path));
            }
            else
            {
                key.DeleteValue(AgentRegistration.Name, false);
                if (mode == StartupMode.Agent) AgentSession.Stop();
            }
            return AgentRegistration.Read(path) == (enable ? StartupMode.Agent : StartupMode.Off);
        }
        catch { return false; }
    }

    // A query of the active plan only. Never change power or lid settings.
    [DllImport("powrprof.dll")]
    private static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr plan);
    [DllImport("powrprof.dll")]
    private static extern uint PowerReadACValueIndex(IntPtr root, ref Guid plan, ref Guid group, ref Guid setting, out uint seconds);
    internal static string SleepStatus() => PowerStatus() + " " + SignInStatus();

    // Docker Desktop and the Agent run per user, so nothing starts at the lock screen after a restart.
    internal static string SignInStatus()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon");
            if (key?.GetValue("AutoAdminLogon") as string == "1") return "Windows signs in automatically after a restart.";
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        return "After a Windows restart, the restaurant starts only when this account signs in. Sign in after every restart, including Windows Update restarts.";
    }

    private static string PowerStatus()
    {
        const string unknown = "Check plugged-in sleep and lid settings in Windows.";
        if (PowerGetActiveScheme(IntPtr.Zero, out var ptr) != 0) return unknown;
        try
        {
            var plan = Marshal.PtrToStructure<Guid>(ptr);
            var sleep = new Guid("238c9fa8-0aad-41ed-83f4-97be242c8f20");
            var timeout = new Guid("29f6c1db-86da-48c5-9fdb-f2b67b1f44da");
            if (PowerReadACValueIndex(IntPtr.Zero, ref plan, ref sleep, ref timeout, out var seconds) != 0) return unknown;
            return seconds == 0 ? "Plugged-in sleep is off. Check laptop lid settings." :
                $"Sleep after {Math.Ceiling(seconds / 60d)} min on AC can interrupt orders. Set sleep to Never.";
        }
        finally { Marshal.FreeHGlobal(ptr); }
    }

    internal static Task<Dashboard> WaitForDocker(string root, Version version, bool checkServices) =>
        PollAsync(() => Maintenance.ProbeAsync(root, version), checkServices,
            LaunchDocker, () => Task.Delay(5000));

    private static void LaunchDocker()
    {
        var exe = DockerPaths.Current().Desktop ??
            throw new FileNotFoundException("Docker Desktop was not found. Start it manually under the installing Windows account.");
        using var process = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false });
    }

    internal static async Task<Dashboard> PollAsync(Func<Task<Dashboard>> read, bool checkServices,
        Action launch, Func<Task> delay)
    {
        var timer = Stopwatch.StartNew();
        var attempted = false;
        while (timer.Elapsed < TimeSpan.FromMinutes(3))
        {
            var state = await read();
            if (state.Pending) return state;
            if (state.Docker == "Running")
            {
                if (!checkServices || Healthy(state)) return state;
            }
            else if (!attempted)
            {
                attempted = true;
                launch();
            }
            await delay();
        }
        throw new TimeoutException("Docker or restaurant services did not become ready within three minutes. Check Docker Desktop and refresh Overview.");
    }

    private static bool Healthy(Dashboard state) =>
        state.Db == "Healthy" && state.Api == "Healthy" && state.Client == "Healthy";

    internal static string StartupProblem { get; private set; } = "Check the installation folder, Docker Desktop and the Production configuration.";
    internal static async Task<bool> CheckAsync(string path)
    {
        try
        {
            if (AgentRegistration.Read(path) != StartupMode.Legacy) return true;
            var root = Directory.GetParent(Path.GetDirectoryName(path)!)!.FullName;
            var version = ReleasePolicy.InstalledVersion(root);
            if (version == null) return false;
            var state = await WaitForDocker(root, version, true);
            if (state.Pending) StartupProblem = "An update did not finish. Open Manager and choose Resolve interrupted update on Overview first.";
            return !state.Pending && Healthy(state);
        }
        catch (FileNotFoundException) { StartupProblem = "Docker Desktop or an installation file is missing. Open Docker Desktop from Start and refresh Manager."; return false; }
        catch (TimeoutException) { StartupProblem = "Services did not become ready in time. Check Docker Desktop and refresh Overview."; return false; }
        catch { return false; }
    }
}
