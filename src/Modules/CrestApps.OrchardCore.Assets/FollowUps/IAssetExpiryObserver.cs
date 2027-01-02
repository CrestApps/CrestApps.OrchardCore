using CrestApps.OrchardCore.Assets.Models;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.FollowUps;

/// <summary>
/// Hears about each step of a warranty's or a software license's follow-up that goes out, such as the workflow events.
/// </summary>
internal interface IAssetExpiryObserver
{
    Task WarrantyEndingAsync(Asset asset, CancellationToken cancellationToken = default);

    Task LicenseExpiringAsync(SoftwareLicense license, CancellationToken cancellationToken = default);
}
