using System.Diagnostics;
using System.IO;
using System.Threading;
using RestaurantManagementSystem.Manager.Core;
using RestaurantManagementSystem.Operations.Core;

namespace RestaurantManagementSystem.Manager;

// Cooperate with the signed-in Agent. Never kill Docker, Manager or another user's processes.
internal sealed class AgentSession(string manager, bool resume) : IDisposable
{
    internal static bool Running()
    {
        if (!Mutex.TryOpenExisting(AgentRegistration.Instance, out var handle)) return false;
        handle.Dispose();
        return true;
    }

    internal static void Stop()
    {
        if (!EventWaitHandle.TryOpenExisting(AgentRegistration.StopSignal, out var signal)) return;
        using (signal) signal.Set();
    }

    internal static async Task<AgentSession> PauseAsync(string manager)
    {
        if (!Running()) return new(manager, false);
        if (AgentRegistration.Read(manager) != StartupMode.Agent)
            throw new SetupProblem("Another Agent session is active. Close it before retrying.");
        Stop();
        for (var i = 0; i < 60; i++)
        {
            await Task.Delay(250);
            if (!Running()) return new(manager, true);
        }
        throw new SetupProblem("The Agent is still stopping. Wait for maintenance to finish and retry.");
    }

    public void Dispose()
    {
        if (!resume) return;
        try
        {
            if (AgentRegistration.Read(manager) != StartupMode.Agent || Running()) return;
            var path = AgentRegistration.PathFor(manager);
            ManagerFiles.VerifyInstallation(path);
            using var process = Process.Start(new ProcessStartInfo(path, "--startup")
                { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(path)! });
        }
        catch
        {
            System.Windows.MessageBox.Show("Agent could not resume. Review the installation and sign in again.",
                "Restaurant System Agent");
        }
    }
}
