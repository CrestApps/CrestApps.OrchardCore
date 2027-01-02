using Microsoft.Extensions.Localization;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Software;

/// <summary>
/// Starts when a software license is deleted.
/// </summary>
public sealed class SoftwareLicenseDeletedEvent : AssetEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SoftwareLicenseDeletedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SoftwareLicenseDeletedEvent(IStringLocalizer<SoftwareLicenseDeletedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => AssetsConstants.Events.SoftwareLicenseDeleted;

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Software License Deleted"];
}
