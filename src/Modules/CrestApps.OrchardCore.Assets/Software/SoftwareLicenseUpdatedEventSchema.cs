using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Software;

internal sealed class SoftwareLicenseUpdatedEventSchema : AssetEventSchema
{
    public override string Name => AssetsConstants.Events.SoftwareLicenseUpdated;

    protected override string DisplayText => "Software License Updated";

    protected override string Description => "Starts when a software license is changed. Input: LicenseId, Number, Product, AccountId, Seats, AssetIds and ExpiresOn.";
}
