using RestaurantManagementSystem.Operations.Core;

namespace RestaurantManagementSystem.Manager.Core;

public sealed class KitMaintenance(string root, ProductionRecords records)
{
    internal static string Storage(string root) =>
        root.Equals(@"C:\RMS", StringComparison.OrdinalIgnoreCase) ? @"C:\RMS" : @"D:\RMS";

    internal static Lifecycle Operations(string root, Action<string> report)
    {
        var cli = DockerPaths.Current().Cli ?? throw new OperationFailure(Failure.Cli);
        return new Lifecycle(root, Storage(root), new LocalCommands(cli, root), report);
    }

    // Manager's caller already holds the shared maintenance gate for a manual backup.
    public void Backup(Version version)
    {
        if (ReleasePolicy.InstalledVersion(root) != version || records.Pending) throw new InvalidDataException();
        var operations = Operations(root, _ => { });
        operations.Engine();
        operations.Backup(version.ToString(), "Manual");
    }

    // Manager's caller holds the shared maintenance gate. Throws NotSupportedException for older API images.
    public void ResetOwner(Version version, string password)
    {
        if (ReleasePolicy.InstalledVersion(root) != version || records.Pending) throw new InvalidDataException();
        Operations(root, _ => { }).ResetOwner(version.ToString(), password);
    }

    // Manager's caller holds the shared maintenance gate. Returns Finished or Reverted.
    public string ResolvePending() => Operations(root, _ => { }).ResolvePending();

    public Task RollbackAsync(Version version, string previous) =>
        MaintenanceGate.RunAsync(new Restaurant(Deployment.Production, version.ToString()), _ =>
        {
            if (records.Rollback(version).Previous.ToString() != previous || ReleasePolicy.InstalledVersion(root) != version)
                throw new InvalidDataException();
            if (!Operations(root, _ => { }).Deploy(version.ToString(), previous, null))
                throw new IOException("Previous applications restored.");
            return Task.CompletedTask;
        });
}
