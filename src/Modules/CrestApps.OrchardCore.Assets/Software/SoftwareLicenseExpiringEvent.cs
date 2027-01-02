using Microsoft.Extensions.Localization;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Software;

/// <summary>
/// Starts with each step of the follow-up of a software license that expires soon: once for each expiry date by default.
/// </summary>
public sealed class SoftwareLicenseExpiringEvent : AssetEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SoftwareLicenseExpiringEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SoftwareLicenseExpiringEvent(IStringLocalizer<SoftwareLicenseExpiringEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => AssetsConstants.Events.SoftwareLicenseExpiring;

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Software License Expiring"];
}
