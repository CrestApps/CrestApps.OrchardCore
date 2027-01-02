namespace CrestApps.OrchardCore.OutboundRules.Services;

/// <summary>
/// Takes the duties a path carried out, such as saying that an AI speaks. An attempt that ends with a duty nobody
/// reported is flagged in its decision.
/// </summary>
public interface IOutboundObligationReporter
{
    /// <summary>
    /// Reports a duty as done.
    /// </summary>
    /// <param name="attemptKey">The attempt's key.</param>
    /// <param name="kind">The duty, one of <see cref="OutboundObligationKinds"/>.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task ReportDoneAsync(string attemptKey, string kind, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reports that the contact ended, so a duty that isn't done by now was missed.
    /// </summary>
    /// <param name="attemptKey">The attempt's key.</param>
    /// <param name="wasAnswered">Whether a person or a machine answered: a call nobody answered has no duties.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task ReportEndedAsync(string attemptKey, bool wasAnswered, CancellationToken cancellationToken = default);
}
