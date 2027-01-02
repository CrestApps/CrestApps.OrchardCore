using Microsoft.Extensions.Localization;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Software;

/// <summary>
/// Starts when a software license is created.
/// </summary>
public sealed class SoftwareLicenseCreatedEvent : AssetEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SoftwareLicenseCreatedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SoftwareLicenseCreatedEvent(IStringLocalizer<SoftwareLicenseCreatedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => AssetsConstants.Events.SoftwareLicenseCreated;

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Software License Created"];
}
