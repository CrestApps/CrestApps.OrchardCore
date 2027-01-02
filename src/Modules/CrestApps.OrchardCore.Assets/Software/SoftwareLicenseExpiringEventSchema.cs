using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Software;

internal sealed class SoftwareLicenseExpiringEventSchema : AssetEventSchema
{
    public override string Name => AssetsConstants.Events.SoftwareLicenseExpiring;

    protected override string DisplayText => "Software License Expiring";

    protected override string Description => "Starts when a software license expires soon, with each step of its follow-up (30 days before by default). Needs the Follow-ups feature. Input: LicenseId, Number, Product, AccountId, Seats, AssetIds and ExpiresOn.";
}
