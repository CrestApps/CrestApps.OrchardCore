namespace CrestApps.OrchardCore.Tickets.Core.Services;

/// <summary>
/// What a route did with a requester's e-mail.
/// </summary>
public enum TicketEmailRouteOutcome
{
    /// <summary>
    /// The route left it: the e-mail goes the usual way.
    /// </summary>
    NotTaken,

    /// <summary>
    /// The route sent it.
    /// </summary>
    Sent,

    /// <summary>
    /// The route holds it back until <see cref="TicketEmailRouteResult.RetryAfterUtc"/>, such as while the mailbox is at
    /// its sending limit.
    /// </summary>
    Held,

    /// <summary>
    /// The requester's address must not or cannot be written to: the e-mail is not sent, this way or another.
    /// </summary>
    Refused,
}
