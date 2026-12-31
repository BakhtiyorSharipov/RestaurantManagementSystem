using System.Text.RegularExpressions;

namespace RestaurantManagementSystem.Operations.Core;

public sealed partial class Lifecycle
{
    public const string OwnerResetLabel = "org.rms.owner-reset";

    // Same rule as Setup's owner password.
    public static bool OwnerPassword(string password) =>
        Regex.IsMatch(password, @"\A[A-Za-z0-9._!@%+-]{14,64}\z");

    // Older API images ignore --reset-owner and would start the web server, so check the image label first.
    public bool SupportsOwnerReset(string version) =>
        docker.Run(["image", "inspect", "--format", $"{{{{index .Config.Labels \"{OwnerResetLabel}\"}}}}", $"rms-api:{version}"]).Trim() == "1";

    // The caller holds the maintenance gate. Uses the installed API image without pulling or starting services.
    public void ResetOwner(string version, string password)
    {
        if (!OwnerPassword(password)) throw new ArgumentException("Use 14-64 letters, digits or . _ ! @ % + -");
        Engine();
        Inspect(version, Service.Database);
        if (!SupportsOwnerReset(version)) throw new NotSupportedException();
        report("Setting the new owner password…");
        docker.Run([.. Prefix, "run", "--rm", "--no-deps", "-T", "--pull", "never", "api", "--reset-owner"], version, password);
    }
}
