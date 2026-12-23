using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Workflows;

/// <summary>
/// Starts when a bank file was sent to the bank, by the site or by a person who recorded it.
/// </summary>
public sealed class AchFileTransmittedEvent : AchOriginationEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AchFileTransmittedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AchFileTransmittedEvent(IStringLocalizer<AchFileTransmittedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string Name => nameof(AchFileTransmittedEvent);

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["ACH File Transmitted"];
}
