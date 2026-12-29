using Microsoft.Win32;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;

namespace RestaurantManagementSystem.Operations.Core;

public enum StartupMode { Off, Legacy, Agent, Conflict }

public static class AgentRegistration
{
    public const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string Name = "RMS-RestaurantStartup";
    public const string FileName = "RMS-Agent.exe";
    public const string StopSignal = @"Local\RMS-RestaurantAgent-Stop";
    public const string Instance = @"Local\RMS-RestaurantAgent";
    public static string PathFor(string manager) => Path.Combine(Path.GetDirectoryName(manager)!, FileName);
    public static string Command(string manager) => $"\"{PathFor(manager)}\" --startup";

    public static StartupMode Classify(string manager, object? value) =>
        value == null ? StartupMode.Off :
        Command(manager).Equals(value) ? StartupMode.Agent :
        $"\"{manager}\" --startup".Equals(value) ? StartupMode.Legacy : StartupMode.Conflict;

    [SupportedOSPlatform("windows")]
    public static StartupMode Read(string manager) =>
        Classify(manager, Registry.GetValue(@"HKEY_CURRENT_USER\" + Key, Name, null));

    public static Restaurant ReadRelease(string root, string? storage = null)
    {
        storage ??= root;
        var logs = Path.Combine(storage + "-Logs", "Production");
        var env = Path.Combine(root, ".env");
        foreach (var path in new[] { root, env, storage + "-Logs", logs })
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                throw new OperationFailure(Failure.Identity);
        try
        {
            File.GetAttributes(Path.Combine(logs, "pending-release.json"));
            throw new OperationFailure(Failure.Pending);
        }
        catch (FileNotFoundException) { }
        var lines = File.ReadLines(env).Where(s => Regex.IsMatch(s, @"^\s*(export\s+)?RMS_VERSION\s*=", RegexOptions.IgnoreCase))
            .Take(2).ToArray();
        if (lines.Length != 1 || !Regex.IsMatch(lines[0], @"\ARMS_VERSION=[0-9]+\.[0-9]+\.[0-9]+\z"))
            throw new OperationFailure(Failure.Version);
        return new Restaurant(Deployment.Production, lines[0][12..]);
    }
}
