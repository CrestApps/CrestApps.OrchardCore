using CrestApps.OrchardCore.Tickets.Core.Indexes;

namespace CrestApps.OrchardCore.Tickets.Core.Services;

/// <summary>
/// Sends a requester's e-mail another way than the site's e-mail service, such as from the mailbox the ticket came in
/// through with its threading headers (the Tickets E-mail feature). <see cref="TicketEmailOutbox"/> asks each route first;
/// one that does not take the e-mail may still change it (add a reference the reply threads by), and the e-mail then
/// goes the usual way. A route that takes it answers for it: an e-mail it refuses is not sent another way.
/// </summary>
public interface ITicketRequesterEmailRoute
{
    /// <summary>
    /// Sends a requester's e-mail, or leaves it to the usual way.
    /// </summary>
    /// <param name="item">The e-mail; a route may change its HTML before leaving it to the usual way.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What became of the e-mail.</returns>
    Task<TicketEmailRouteResult> TrySendAsync(TicketEmailOutboxItem item, CancellationToken cancellationToken = default);
}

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

/// <summary>
/// The answer of an <see cref="ITicketRequesterEmailRoute"/>.
/// </summary>
public sealed class TicketEmailRouteResult
{
    private TicketEmailRouteResult(TicketEmailRouteOutcome outcome, string reason = null, DateTime? retryAfterUtc = null)
    {
        Outcome = outcome;
        Reason = reason;
        RetryAfterUtc = retryAfterUtc;
    }

    /// <summary>
    /// Gets the answer of a route that leaves the e-mail to the usual way.
    /// </summary>
    public static TicketEmailRouteResult NotTaken { get; } = new(TicketEmailRouteOutcome.NotTaken);

    /// <summary>
    /// Gets the answer of a route that sent the e-mail.
    /// </summary>
    public static TicketEmailRouteResult Sent { get; } = new(TicketEmailRouteOutcome.Sent);

    /// <summary>
    /// Gets what became of the e-mail.
    /// </summary>
    public TicketEmailRouteOutcome Outcome { get; }

    /// <summary>
    /// Gets why the e-mail was held back or refused, in the user's language, if known.
    /// </summary>
    public string Reason { get; }

    /// <summary>
    /// Gets when an e-mail held back may be tried again.
    /// </summary>
    public DateTime? RetryAfterUtc { get; }

    /// <summary>
    /// The answer of a route that holds the e-mail back.
    /// </summary>
    /// <param name="retryAfterUtc">When it may be tried again.</param>
    /// <param name="reason">Why it is held back.</param>
    /// <returns>The answer.</returns>
    public static TicketEmailRouteResult Held(DateTime retryAfterUtc, string reason)
        => new(TicketEmailRouteOutcome.Held, reason, retryAfterUtc);

    /// <summary>
    /// The answer of a route whose recipient is refused.
    /// </summary>
    /// <param name="reason">Why.</param>
    /// <returns>The answer.</returns>
    public static TicketEmailRouteResult Refused(string reason)
        => new(TicketEmailRouteOutcome.Refused, reason);
}
