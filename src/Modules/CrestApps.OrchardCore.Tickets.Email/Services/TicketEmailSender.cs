using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Tickets.Email.Services;

/// <summary>
/// Who the address an e-mail came from is to a ticket. It says nothing of whether the e-mail really came from there.
/// </summary>
/// <param name="Role">What the address is to the ticket.</param>
/// <param name="Party">The party it is, empty for a requester kept by name only and for somebody unknown.</param>
public readonly record struct TicketEmailSender(TicketEmailSenderRole Role, PartyRef Party);
