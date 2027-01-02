using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Facts;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Keeps the decisions. Every change is a transaction of its own, so a permit that was used stays used when the work
/// around it is undone, and two nodes can't both use it.
/// </summary>
public interface IOutboundDecisionStore
{
    /// <summary>
    /// Returns the decision of an attempt, or <see langword="null"/>.
    /// </summary>
    /// <param name="attemptKey">The attempt's key.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<OutboundDecisionRecord> FindAsync(string attemptKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns a decision by its id, or <see langword="null"/>.
    /// </summary>
    /// <param name="decisionId">The decision's id.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<OutboundDecisionRecord> FindByIdAsync(string decisionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates the record of an attempt or changes the one there is. When somebody else changed it meanwhile, the change
    /// is made again on what they left.
    /// </summary>
    /// <param name="attemptKey">The attempt's key.</param>
    /// <param name="create">Makes a new record; <see langword="null"/> to change only one that exists.</param>
    /// <param name="change">Changes the record, and returns whether to save it.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>The record as it is stored, or <see langword="null"/> when there is none.</returns>
    Task<OutboundDecisionRecord> SaveAsync(
        string attemptKey,
        Func<OutboundDecisionRecord> create,
        Func<OutboundDecisionRecord, bool> change,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the contacts that count for the caps of a person.
    /// </summary>
    /// <param name="destinations">The person's numbers, in E.164 form.</param>
    /// <param name="party">The person as <c>kind:id</c>, or <see langword="null"/> for a bare number.</param>
    /// <param name="sinceUtc">From when.</param>
    /// <param name="nowUtc">Now: a permit that ended unused before it doesn't count.</param>
    /// <param name="exceptAttemptKey">The attempt that is decided about.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<IReadOnlyList<AttemptFact>> ListAttemptsAsync(
        IReadOnlyCollection<string> destinations,
        string party,
        DateTime sinceUtc,
        DateTime nowUtc,
        string exceptAttemptKey,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns a page of decisions, newest first.
    /// </summary>
    /// <param name="query">Which decisions.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    Task<OutboundDecisionPage> PageAsync(OutboundDecisionQuery query, CancellationToken cancellationToken = default);
}
