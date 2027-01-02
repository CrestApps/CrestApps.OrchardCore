using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Software;

internal sealed class AssetWarrantyExpiringEventSchema : AssetEventSchema
{
    public override string Name => AssetsConstants.Events.AssetWarrantyExpiring;

    protected override string DisplayText => "Asset Warranty Expiring";

    protected override string Description => "Starts when an asset's warranty ends soon, with each step of its follow-up (30 days before by default). Needs the Follow-ups feature. Input: AssetId, Number, Name and EndDate.";
}
