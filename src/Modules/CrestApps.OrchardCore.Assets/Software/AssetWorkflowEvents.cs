using CrestApps.OrchardCore.Assets.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Services;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Software;

/// <summary>
/// Starts the software license events after the unit of work commits.
/// </summary>
internal static class AssetWorkflowEvents
{
    public static Task TriggerAsync(string name, SoftwareLicense license)
    {
        var input = new Dictionary<string, object>
        {
            ["LicenseId"] = license.ItemId,
            ["Number"] = license.Number,
            ["Product"] = license.Product,
            ["AccountId"] = license.AccountId,
            ["Seats"] = license.Seats,
            ["AssetIds"] = license.AssetIds?.ToArray() ?? [],
            ["ExpiresOn"] = license.ExpiresOn?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        };

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(name, input, license.ItemId));

        return Task.CompletedTask;
    }
}
