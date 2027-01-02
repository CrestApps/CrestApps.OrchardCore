namespace CrestApps.OrchardCore.Tickets.Core.Services;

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
