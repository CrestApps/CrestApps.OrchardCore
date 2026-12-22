using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// Takes part in sending and revising an estimate, under its lock and in its unit of work, so what a module keeps on the
/// estimate is saved with it or not at all. Unlike <see cref="IEstimateObserver"/>, a handler can refuse.
/// </summary>
public interface IEstimateLifecycleHandler
{
    /// <summary>
    /// Called after the estimate has its number, dates and totals, before it is saved as sent. The handler can freeze what
    /// it adds to the offer. It never saves the session.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Why the estimate can't be sent, or an empty list.</returns>
    Task<IReadOnlyList<string>> SendingAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<string>>([]);

    /// <summary>
    /// Called before a sent estimate is declined, canceled, replaced by a revision (canceled) or expired. A handler that
    /// holds the customer's signature refuses.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <param name="status">What it would become.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Why it can't, or an empty list.</returns>
    Task<IReadOnlyList<string>> ClosingAsync(Estimate estimate, EstimateStatus status, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<string>>([]);

    /// <summary>
    /// Whether staff can still decline, cancel or revise the estimate, for the buttons on its page. It changes nothing, and
    /// <see cref="ClosingAsync"/> has the last word.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<bool> CanCloseAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => Task.FromResult(true);

    /// <summary>
    /// Called with a new revision before it is saved, to carry over what the handler keeps on the original.
    /// </summary>
    /// <param name="original">The estimate revised.</param>
    /// <param name="revision">Its new draft.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task RevisingAsync(Estimate original, Estimate revision, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
