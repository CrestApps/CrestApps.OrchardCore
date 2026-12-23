using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Workflows;

/// <summary>
/// Starts when the bank returns a payment, once per return.
/// </summary>
public sealed class AchReturnReceivedEvent : AchOriginationEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AchReturnReceivedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AchReturnReceivedEvent(IStringLocalizer<AchReturnReceivedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string Name => nameof(AchReturnReceivedEvent);

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["ACH Return Received"];
}
