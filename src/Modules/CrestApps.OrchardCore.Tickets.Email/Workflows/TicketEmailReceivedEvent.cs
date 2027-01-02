using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Tickets.Email.Workflows;

/// <summary>
/// Starts when an e-mail opens a ticket or is added to one.
/// </summary>
public sealed class TicketEmailReceivedEvent : TicketEmailEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TicketEmailReceivedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TicketEmailReceivedEvent(IStringLocalizer<TicketEmailReceivedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => TicketsEmailConstants.Events.EmailReceived;

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Ticket E-mail Received"];
}
