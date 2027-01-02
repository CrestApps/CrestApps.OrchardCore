using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Software;

internal sealed class SoftwareLicenseDeletedEventSchema : AssetEventSchema
{
    public override string Name => AssetsConstants.Events.SoftwareLicenseDeleted;

    protected override string DisplayText => "Software License Deleted";

    protected override string Description => "Starts when a software license is deleted. Input: LicenseId, Number, Product, AccountId, Seats, AssetIds and ExpiresOn.";
}
