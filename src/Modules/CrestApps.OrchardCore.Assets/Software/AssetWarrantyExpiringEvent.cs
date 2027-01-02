using Microsoft.Extensions.Localization;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Software;

/// <summary>
/// Starts with each step of the follow-up of a warranty that ends soon: once for each end date by default.
/// </summary>
public sealed class AssetWarrantyExpiringEvent : AssetEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AssetWarrantyExpiringEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AssetWarrantyExpiringEvent(IStringLocalizer<AssetWarrantyExpiringEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => AssetsConstants.Events.AssetWarrantyExpiring;

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Asset Warranty Expiring"];
}
