namespace CrestApps.OrchardCore.Tickets.Email.Services;

/// <summary>
/// What the address an e-mail came from is to a ticket.
/// </summary>
public enum TicketEmailSenderRole
{
    /// <summary>
    /// Nobody the ticket knows.
    /// </summary>
    Unknown,

    /// <summary>
    /// The ticket's requester.
    /// </summary>
    Requester,

    /// <summary>
    /// A participant of the ticket, or one of the people of its account.
    /// </summary>
    Person,

    /// <summary>
    /// A user who may reply on the ticket and is not its requester.
    /// </summary>
    Agent,

    /// <summary>
    /// An agent whose account is disabled or locked out, who writes nothing on the ticket.
    /// </summary>
    BlockedAgent,

    /// <summary>
    /// A user who asked for the ticket, takes part in it or is a member of its account, but never confirmed the address,
    /// so nobody knows that it is theirs.
    /// </summary>
    Unconfirmed,
}
