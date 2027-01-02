namespace CrestApps.OrchardCore.Tickets.Email.Services;

/// <summary>
/// What an e-mail did to a ticket.
/// </summary>
public enum TicketEmailKind
{
    /// <summary>
    /// It opened a ticket.
    /// </summary>
    NewTicket,

    /// <summary>
    /// It was a public reply from the requester's side: the requester, a participant or a person of the account.
    /// </summary>
    Reply,

    /// <summary>
    /// It was an agent's reply.
    /// </summary>
    AgentReply,

    /// <summary>
    /// It named the ticket, but came from an address the ticket doesn't know or the receiving side did not vouch for, or
    /// from an agent whose account is disabled or locked out, so it became an internal note with a warning.
    /// </summary>
    Note,

    /// <summary>
    /// It replied to a ticket closed past its reopen window and opened a follow-up.
    /// </summary>
    FollowUp,
}
