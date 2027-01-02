using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Tickets.Email.Workflows;

/// <summary>
/// Starts when an e-mail address is mapped to a desk, changed or unmapped.
/// </summary>
public sealed class TicketEmailAddressChangedEvent : TicketEmailEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TicketEmailAddressChangedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TicketEmailAddressChangedEvent(IStringLocalizer<TicketEmailAddressChangedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => TicketsEmailConstants.Events.AddressChanged;

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Ticket E-mail Address Changed"];
}
