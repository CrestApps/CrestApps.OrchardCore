using Microsoft.Extensions.Localization;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Software;

/// <summary>
/// Starts when a software license is changed.
/// </summary>
public sealed class SoftwareLicenseUpdatedEvent : AssetEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SoftwareLicenseUpdatedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SoftwareLicenseUpdatedEvent(IStringLocalizer<SoftwareLicenseUpdatedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => AssetsConstants.Events.SoftwareLicenseUpdated;

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Software License Updated"];
}
