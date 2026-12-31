using System.Diagnostics;
using System.Runtime.InteropServices;
using RestaurantManagementSystem.Manager.Core;
using RestaurantManagementSystem.Operations.Core;

namespace RestaurantManagementSystem.Agent;

internal sealed class Program(string root, string manager, DesktopProbes docker) : IAgentHost
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBox(IntPtr owner, string message, string caption, uint flags);

    private static void Warn(string message) =>
        MessageBox(IntPtr.Zero, message, "Restaurant System Agent", 0x30);

    private static async Task<int> Main(string[] args)
    {
        if (args is ["--check-package"])
        {
            // Offline only. Exercise the published dependencies without accessing the installation or registry.
            var site = new Restaurant(Deployment.Production, "1.0.26");
            var entry = AgentRegistration.Command(@"D:\RMS\Manager\RMS-Manager.exe");
            return site.Name(Service.Database) == "rms-db" && entry == "\"D:\\RMS\\Manager\\RMS-Agent.exe\" --startup" &&
                DockerPaths.Resolve(@"C:\Programs", @"C:\Local", _ => false).Cli == null ? 0 : 1;
        }
        var path = Environment.ProcessPath!;
        var directory = Path.GetDirectoryName(path)!;
        var manager = Path.Combine(directory, "RMS-Manager.exe");
        if (!new[] { @"C:\RMS\Manager\RMS-Agent.exe", @"D:\RMS\Manager\RMS-Agent.exe" }
                .Contains(path, StringComparer.OrdinalIgnoreCase)) return 2;

        if (args is not ["--startup"]) return await ScheduledAsync(path, args);

        using var instance = new Mutex(false, AgentRegistration.Instance, out var created);
        if (!created) return 0;
        using var stop = new EventWaitHandle(false, EventResetMode.ManualReset, AgentRegistration.StopSignal);
        using var cancellation = new CancellationTokenSource();
        var signal = ThreadPool.RegisterWaitForSingleObject(stop, (_, _) => { try { cancellation.Cancel(); } catch (ObjectDisposedException) { } }, null, Timeout.Infinite, true);
        var root = Directory.GetParent(directory)!.FullName;
        try
        {
            if (AgentRegistration.Read(manager) != StartupMode.Agent) return 0;
            var marker = path + ".sha256";
            if (new FileInfo(marker).Length != 64 || File.GetAttributes(marker).HasFlag(FileAttributes.ReparsePoint) ||
                await Installation.CheckAsync(path, File.ReadAllText(marker), cancellation.Token) != Integrity.Verified)
                throw new InvalidDataException();
            if (DockerPaths.Current().Cli is not { } cli)
            {
                Warn("Docker Desktop was not found. Check the installation under this Windows account.");
                return 1;
            }
            var host = new Program(root, manager, new DesktopProbes(cli));
            await new AgentSupervisor(host).RunAsync(cancellation.Token);
            return 0;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { return 0; }
        catch
        {
            Warn("Agent could not verify the installation or startup configuration. Check the restaurant folder and use Repair Manager in verified Setup.");
            return 1;
        }
        finally { signal.Unregister(null); }
    }

    // Task Scheduler runs these independently of the optional interactive supervisor.
    private static async Task<int> ScheduledAsync(string path, string[] args)
    {
        try
        {
            var schedule = RestaurantSchedule.Parse(args);
            var directory = Path.GetDirectoryName(path)!;
            var root = Directory.GetParent(directory)!.FullName;
            var marker = path + ".sha256";
            if (new FileInfo(marker).Length != 64 ||
                File.GetAttributes(directory).HasFlag(FileAttributes.ReparsePoint) ||
                File.GetAttributes(marker).HasFlag(FileAttributes.ReparsePoint) ||
                await Installation.CheckAsync(path, File.ReadAllText(marker), default) != Integrity.Verified)
                return 2;
            if (schedule.Arguments(RestaurantSchedule.InstalledPin(root)) != string.Join(" ", args)) return 2;
            var site = AgentRegistration.ReadRelease(root);
            var cli = DockerPaths.Current().Cli ?? throw new FileNotFoundException();
            await MaintenanceGate.RunAsync(site, _ =>
            {
                if (schedule.Arguments(RestaurantSchedule.InstalledPin(root)) != string.Join(" ", args) ||
                    AgentRegistration.ReadRelease(root).Version != site.Version)
                    throw new InvalidDataException();
                var lifecycle = new Lifecycle(root, root, new LocalCommands(cli, root), _ => { });
                if (schedule.Backup) lifecycle.Nightly();
                else lifecycle.RetainImages(site.Version, sweepPulled: true);
                return Task.CompletedTask;
            });
            return 0;
        }
        catch (Exception error)
        {
            // Checks before the job starts used to fail silently. Leave a line Manager can explain.
            try { RecordScheduledFailure(path, args, error); } catch { /* The task result still reports the failure. */ }
            return 1;
        }
    }

    private static void RecordScheduledFailure(string path, string[] args, Exception error)
    {
        var root = Directory.GetParent(Path.GetDirectoryName(path)!)!.FullName;
        if (root is not (@"C:\RMS" or @"D:\RMS")) return;
        var logs = Path.Combine(root + "-Logs", "Production");
        if (!Directory.Exists(logs) || File.GetAttributes(logs).HasFlag(FileAttributes.ReparsePoint)) return;
        var pending = File.Exists(Path.Combine(logs, "pending-release.json"));
        if (RestaurantSchedule.Parse(args).Backup)
        {
            var log = Path.Combine(logs, $"backup-{DateTime.Now:yyyy-MM-dd}.log");
            if (File.Exists(log) && File.ReadLines(log).LastOrDefault()?.StartsWith("Nightly maintenance failed") == true) return;
            var reason = pending ? "Pending" : error is OperationFailure f ? f.Reason.ToString() : "installation check";
            File.AppendAllText(log, $"Nightly maintenance failed: Local checks failed ({reason})\n");
        }
        else File.WriteAllText(Path.Combine(logs, "image-retention-status.json"), System.Text.Json.JsonSerializer.Serialize(
            new { status = pending ? "Pending" : "Failed", removed = 0, scope = "Production", attempts = 1 }));
    }

    public IProbes Probes => docker;

    public Restaurant Current()
    {
        if (AgentRegistration.Read(manager) != StartupMode.Agent) throw new AgentDisabledException();
        return AgentRegistration.ReadRelease(root);
    }

    private void Check(Restaurant site, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (Current().Version != site.Version) throw new OperationFailure(Failure.Version);
    }

    public async Task<bool> ReadyAsync(Restaurant site, CancellationToken token)
    {
        var snapshot = await new DockerHealth(docker).CheckAsync(site, token: token);
        if (snapshot.EngineError is Failure.Platform or Failure.Cli) throw new OperationFailure(snapshot.EngineError.Value);
        foreach (var item in snapshot.Services)
        {
            if (item.Error is Failure.Identity or Failure.Volume or Failure.InvalidResponse)
                throw new OperationFailure(item.Error.Value);
            if (item.Container is { } container &&
                !string.Equals(container.WorkingDirectory, root, StringComparison.OrdinalIgnoreCase))
                throw new OperationFailure(Failure.Identity);
        }
        return snapshot.Ready;
    }

    public Task LaunchAsync(Restaurant site, CancellationToken token) =>
        MaintenanceGate.RunAsync(site, ct =>
        {
            Check(site, ct);
            var exe = DockerPaths.Current().Desktop ?? throw new OperationFailure(Failure.Cli);
            using var current = Process.GetCurrentProcess();
            var desktops = Process.GetProcessesByName("Docker Desktop");
            try
            {
                if (desktops.Any(p => !p.HasExited && p.SessionId == current.SessionId)) return Task.CompletedTask;
            }
            finally { foreach (var desktop in desktops) desktop.Dispose(); }
            Check(site, ct);
            using var process = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false });
            return Task.CompletedTask;
        }, token);

    public Task RecoverAsync(Restaurant site, CancellationToken token) =>
        MaintenanceGate.RunAsync(site, async ct =>
        {
            Check(site, ct);
            await new ServiceControl(site, root, docker).RestoreAsync(false, () => Check(site, ct), ct);
        }, token);

    public void Report(AgentEvent update)
    {
        try { AgentJournal.Write(root, update); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { }
        if (update.State == AgentState.Attention)
            _ = Task.Run(() => Warn(update.Error == Failure.Pending
                ? "A restaurant update did not finish, for example after a power cut. Open Restaurant System Manager and choose Resolve interrupted update on Overview."
                : $"Restaurant recovery needs attention ({update.Error}). Check Docker Desktop and open Manager → Logs. Automatic starts pause until it is healthy again."));
    }
}
