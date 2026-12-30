using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace Rms.Staging;

internal sealed partial class WindowsTasks
{
    internal Action<Action> PrepareUpgrade(string archive)
    {
        var definitions = new List<(Schedule Job, string Xml, string Arguments, bool Enabled)>();
        foreach (var job in Schedule.All)
        {
            var item = Read(job);
            dynamic def = item.Definition;
            if (!item.Row.Native || item.Row.State.Contains("Running") || item.Row.Warning.Length != 0)
                throw new InvalidDataException("Wait for idle, verified native tasks.");
            string xml = def.XmlText;
            File.WriteAllText(Path.Combine(archive, job.Name + ".xml"), xml, Encoding.Unicode);
            string arguments = def.Actions[1].Arguments;
            var plan = NativeJob.Parse(arguments.Split(' '));
            var next = ScheduleUpgrade.Repin(root, registeredRunner!, plan, Path.Combine(archive, "candidate.exe"));
            definitions.Add((job, xml, next.Arguments, item.Row.Enabled));
        }

        // Never import a saved task from disk. Reuse the validated in-memory definitions.
        return verify =>
        {
            var changed = new Stack<(Schedule Job, string Before, string After)>();
            void Register(Schedule job, string expected, string replacement)
            {
                dynamic folder = Folder();
                dynamic task = folder.GetTask(job.Name);
                dynamic def = task.Definition;
                if ((string)def.XmlText != expected || (int)task.State is 2 or 4 || (int)task.GetInstances(0).Count != 0)
                    throw new InvalidDataException("Task changed during Manager update.");
                def.XmlText = replacement;
                var flags = 4 | 32 | ((bool)def.Settings.Enabled ? 0 : 8);
                folder.RegisterTaskDefinition(job.Name, def, flags, def.Principal.UserId, null, 3, null);
            }
            void Refresh()
            {
                foreach (var (job, xml, arguments, enabled) in definitions)
                {
                    var plan = NativeJob.Parse(arguments.Split(' '));
                    if (plan.Pin != NativeJob.Digest(root, registeredRunner!, plan.Id, plan.Options))
                        throw new InvalidDataException("Runner or Compose changed during update.");
                    var replacement = ScheduleUpgrade.Rewrite((object)ServiceConnection().NewTask(0), xml, plan);
                    Register(job, xml, replacement);
                    changed.Push((job, xml, replacement));
                    var check = Read(job);
                    dynamic saved = check.Definition;
                    if ((string)saved.XmlText != replacement || check.Row.Enabled != enabled || check.Row.Warning != "")
                        throw new InvalidDataException("Saved task differs from the approved definition.");
                }
            }
            void Restore()
            {
                var failures = new List<Exception>();
                while (changed.TryPop(out var item))
                {
                    try
                    {
                        Register(item.Job, item.After, item.Before);
                        if ((string)Folder().GetTask(item.Job.Name).Definition.XmlText != item.Before)
                            throw new InvalidDataException();
                    }
                    catch (Exception error) { failures.Add(error); }
                }
                if (failures.Count > 0) throw new AggregateException(failures);
            }
            ManagerSwap.Apply(registeredRunner!, Path.Combine(archive, "candidate.exe"),
                Path.Combine(archive, "previous.bak"), Refresh, verify, Restore);
        };
    }
}

internal static class ManagerUpdate
{
    internal const string Name = "RMS-Staging-Manager.exe";
    private static string Executable => Environment.ProcessPath!;
    private static string Key(string root, string exe) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(root + "\0" + exe)))[..24];
    private static string Preference(string root, string exe) =>
        Path.Combine(RunHistory.DirectoryPath, Key(root, exe) + ".auto");
    internal static bool Automatic(string root) => File.Exists(Preference(root, Executable));
    internal static void OptIn(string root, bool enabled)
    {
        Directory.CreateDirectory(RunHistory.DirectoryPath);
        var path = Preference(root, Executable);
        if (enabled) File.Open(path, FileMode.CreateNew).Dispose();
        else File.Delete(path);
    }

    internal static string Revision(string path) => FileVersionInfo.GetVersionInfo(path).ProductVersion?.Split('+').Last() ?? "";
    private static string Hash(string file)
    {
        if (File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException();
        using var stream = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static Process Start(string file, string root, params string[] args)
    {
        var info = new ProcessStartInfo(file) { UseShellExecute = false, WorkingDirectory = root };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        return Process.Start(info) ?? throw new IOException();
    }

    internal static bool Begin(string root, BuildInfo build, bool interactive, string digest = "-")
    {
        if (!build.Ready || !BuildInfo.ValidSha(build.Sha) || build.Sha == Revision(Executable)) return false;
        if (Path.GetFileName(Executable) != Name || !BuildInfo.ValidSha(Revision(Executable)))
            throw new InvalidDataException("Use the published Staging Manager.");
        if (!interactive && Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Name))
            .Any(p => p.Id != Environment.ProcessId && p.SessionId == Process.GetCurrentProcess().SessionId)) return false;
        if (!interactive)
        {
            // Never starve automatic deployment if the Manager download is unavailable.
            var attempt = Preference(root, Executable) + ".attempt";
            if (!UpdateAttempt.Due(attempt, build.Sha, DateTime.UtcNow)) return false;
            using var lease = File.Open(Executable + ".update-lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            File.WriteAllText(attempt, build.Sha);
        }
        var folder = Path.Combine(Path.GetDirectoryName(Executable)!, ".rms-staging-updater");
        Directory.CreateDirectory(folder);
        if (File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException();
        var helper = Path.Combine(folder, "upgrade.exe");
        var temp = helper + "." + Guid.NewGuid().ToString("N");
        File.Copy(Executable, temp);
        File.Move(temp, helper, true);
        if (Hash(helper) != Hash(Executable)) throw new InvalidDataException();
        using var worker = Start(helper, root, "--apply-update", Environment.ProcessId.ToString(), build.Sha,
            interactive ? "interactive" : "scheduled", digest);
        return true;
    }

    private static async Task Download(ManagerArtifact artifact, string target)
    {
        var gh = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "GitHub CLI", "gh.exe");
        if (!File.Exists(gh)) throw new InvalidDataException("Install GitHub CLI and sign in.");
        var info = new ProcessStartInfo(gh)
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            CreateNoWindow = true, ArgumentList = { "api", "--hostname", "github.com",
                $"repos/{BuildInfo.Repo}/actions/artifacts/{artifact.Id}/zip" }
        };
        info.Environment["GH_PROMPT_DISABLED"] = "1";
        using var cli = Process.Start(info)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(15));
        try
        {
            var errors = cli.StandardError.ReadToEndAsync(timeout.Token);
            using var data = new MemoryStream();
            var buffer = new byte[81920];
            int n;
            while ((n = await cli.StandardOutput.BaseStream.ReadAsync(buffer, timeout.Token)) > 0)
            {
                if (data.Length + n > artifact.Size) throw new InvalidDataException();
                data.Write(buffer, 0, n);
            }
            await cli.WaitForExitAsync(timeout.Token);
            await errors;
            if (cli.ExitCode != 0) throw new InvalidDataException("Check GitHub CLI sign-in and Actions access.");
            artifact.Extract(data, target);
        }
        finally { if (!cli.HasExited) cli.Kill(true); }
    }

    internal static async Task<int> Apply(string root, int parent, string sha, bool interactive, string digest)
    {
        var folder = Path.GetDirectoryName(Executable)!;
        var archive = Path.Combine(folder, Guid.NewGuid().ToString("N"));
        var target = Path.Combine(Path.GetDirectoryName(folder)!, Name);
        var outcome = "Manager update failed. Review GitHub access, files and task definitions.";
        var reopen = false;
        try
        {
            if (Path.GetFileName(Executable) != "upgrade.exe" || Path.GetFileName(folder) != ".rms-staging-updater" ||
                File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint) ||
                !BuildInfo.ValidSha(sha) || Hash(Executable) != Hash(target) ||
                (!interactive && !File.Exists(Preference(root, target)))) return 2;
            try
            {
                using var process = Process.GetProcessById(parent);
                if (!process.WaitForExit(30000)) return 2;
            }
            catch (ArgumentException) { /* Parent already exited. */ }
            using var lease = File.Open(target + ".update-lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            reopen = interactive;
            var build = await Operations.Latest();
            var records = Records.Read(Dashboard.Version(root));
            if (!build.Ready || build.Sha != sha || records.Pending || records.Commit == null || records.Blocks(build))
                throw new InvalidDataException("Build changed or rolled back.");
            try { UpdateArchive.Prune(folder, 2); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* Retry on the next update. */ }
            Directory.CreateDirectory(archive);
            var candidate = Path.Combine(archive, "candidate.exe");
            var artifact = await Operations.Artifact(build);
            if (interactive && artifact.Hash != digest) throw new InvalidDataException("Artifact changed after review.");
            await Download(artifact, candidate);
            var latest = await Operations.Latest();
            var state = Records.Read(Dashboard.Version(root));
            if (Revision(candidate) != sha || Hash(Executable) != Hash(target) || build != latest ||
                state.Pending || state.Commit == null || state.Blocks(latest))
                throw new InvalidDataException("Manager revision or CI changed.");
            var expected = Hash(candidate);
            if (!interactive && !File.Exists(Preference(root, target))) return 2;
            if (!interactive && !new WindowsTasks(root, target).Snapshot().Single(r => r.Job.Id == Job.Staging).Enabled)
            {
                outcome = "Manager update cancelled because Staging is paused.";
                return 2;
            }
            var tasks = new WindowsTasks(root, target);
            var apply = tasks.PrepareUpgrade(archive);
            apply(() =>
            {
                if (Hash(target) != expected) throw new InvalidDataException();
                using var check = Start(target, root, "--verify-tasks", root);
                if (!check.WaitForExit(30000)) { check.Kill(true); check.WaitForExit(); throw new TimeoutException(); }
                if (check.ExitCode != 0) throw new InvalidDataException("New Manager rejected the refreshed tasks.");
            });
            outcome = "Manager updated and task pins verified " + sha[..8];
            return 0;
        }
        catch (AggregateException) { outcome = "Incomplete rollback. Review " + archive; reopen = false; return 2; }
        catch (Exception e)
        {
            outcome = "Update stopped. " + (e is InvalidDataException ? e.Message : ScheduleResult.Explain(e));
            return 1;
        }
        finally
        {
            try { RunHistory.Record(RunHistory.DirectoryPath, Job.Staging, outcome, DateTimeOffset.Now); } catch { }
            if (reopen && File.Exists(target))
            {
                try { Start(target, root, "--root", root).Dispose(); }
                catch (System.ComponentModel.Win32Exception) { /* Windows may be signing out. */ }
            }
        }
    }
}
