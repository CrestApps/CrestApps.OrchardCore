using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Software;

internal sealed class SoftwareLicenseCreatedEventSchema : AssetEventSchema
{
    public override string Name => AssetsConstants.Events.SoftwareLicenseCreated;

    protected override string DisplayText => "Software License Created";

    protected override string Description => "Starts when a software license is created. Input: LicenseId, Number, Product, AccountId, Seats, AssetIds and ExpiresOn.";
}
