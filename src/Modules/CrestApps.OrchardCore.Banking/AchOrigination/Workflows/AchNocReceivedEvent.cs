using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Workflows;

/// <summary>
/// Starts when the bank sends a notice of change for an account, once per notice.
/// </summary>
public sealed class AchNocReceivedEvent : AchOriginationEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AchNocReceivedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AchNocReceivedEvent(IStringLocalizer<AchNocReceivedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string Name => nameof(AchNocReceivedEvent);

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["ACH Notice of Change Received"];
}
