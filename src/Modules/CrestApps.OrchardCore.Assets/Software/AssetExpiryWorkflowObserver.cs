using CrestApps.OrchardCore.Assets.FollowUps;
using CrestApps.OrchardCore.Assets.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Services;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Software;

/// <summary>
/// Starts the expiring events when a step of the follow-up of a warranty or a software license goes out.
/// </summary>
internal sealed class AssetExpiryWorkflowObserver : IAssetExpiryObserver
{
    public Task WarrantyEndingAsync(Asset asset, CancellationToken cancellationToken = default)
    {
        var input = new Dictionary<string, object>
        {
            ["AssetId"] = asset.ItemId,
            ["Number"] = asset.Number,
            ["Name"] = asset.Name,
            ["EndDate"] = asset.Warranty?.EndDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        };

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(AssetsConstants.Events.AssetWarrantyExpiring, input, asset.ItemId));

        return Task.CompletedTask;
    }

    public Task LicenseExpiringAsync(SoftwareLicense license, CancellationToken cancellationToken = default)
        => AssetWorkflowEvents.TriggerAsync(AssetsConstants.Events.SoftwareLicenseExpiring, license);
}
