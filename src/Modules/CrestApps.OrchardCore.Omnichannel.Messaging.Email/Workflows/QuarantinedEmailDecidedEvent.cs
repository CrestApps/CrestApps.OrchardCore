using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Workflows;

/// <summary>
/// Starts when a quarantined email is released or dismissed.
/// </summary>
public sealed class QuarantinedEmailDecidedEvent : EmailEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="QuarantinedEmailDecidedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public QuarantinedEmailDecidedEvent(IStringLocalizer<QuarantinedEmailDecidedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => nameof(QuarantinedEmailDecidedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Quarantined Email Released or Dismissed"];
}
