using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Workflows;

/// <summary>
/// Starts when an inbound email is quarantined.
/// </summary>
public sealed class EmailQuarantinedEvent : EmailEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EmailQuarantinedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public EmailQuarantinedEvent(IStringLocalizer<EmailQuarantinedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => nameof(EmailQuarantinedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Email Quarantined"];
}
