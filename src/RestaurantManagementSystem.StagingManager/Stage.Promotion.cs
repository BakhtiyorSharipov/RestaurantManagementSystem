using RestaurantManagementSystem.Operations.Core;

namespace Rms.Staging;

internal sealed partial class Stage
{
    // Read-only. Proves the running Staging release matches its receipt, the deployed checkout
    // and the latest passing master, then returns the public RMS-STAGING line for the release PR.
    internal string PromotionLine(BuildInfo latest, string checkout, string checkoutCommit)
    {
        Check();
        Need(latest.Ready && latest.Sha == checkoutCommit,
            "Staging is not running the latest passing master. Deploy it and test before preparing a release.");
        Need(!Path.Exists(Receipt(current, true)), "This Staging release was rolled back.");
        var receipt = Json(File.ReadAllText(Receipt(current)));
        var line = ReleasePromotion.PromotionLine(receipt, current, checkoutCommit, ReleasePromotion.Migrations(checkout));
        Inspect(current, Service.Database);
        foreach (var (app, service) in new[] { ("api", Service.Api), ("client", Service.Frontend) })
        {
            var running = Inspect(current, service).Image;
            var image = Json(Run("image", "inspect", Field(receipt.GetProperty("references"), app)))[0];
            Need(Field(image, "Id") == Field(receipt.GetProperty("images"), app) && running == Field(image, "Id") &&
                Field(image.GetProperty("Config").GetProperty("Labels"), "org.opencontainers.image.revision") == checkoutCommit,
                $"Staging {app} identity mismatch.");
        }
        Need(ready(site.Frontend), "Staging frontend unavailable.");
        return line;
    }
}
