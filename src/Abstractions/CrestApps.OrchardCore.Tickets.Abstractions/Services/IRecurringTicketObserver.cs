using CrestApps.OrchardCore.Tickets.Models;

namespace CrestApps.OrchardCore.Tickets.Services;

/// <summary>
/// Told what a recurring ticket schedule did, after the ticket is saved: workflows and other modules react to it.
/// </summary>
public interface IRecurringTicketObserver
{
    /// <summary>
    /// An occurrence opened a ticket.
    /// </summary>
    /// <param name="schedule">The schedule.</param>
    /// <param name="occurrence">The occurrence.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    Task CreatedAsync(RecurringTicketSchedule schedule, RecurringTicketOccurrence occurrence, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// An occurrence was skipped because the previous ticket was still open.
    /// </summary>
    /// <param name="schedule">The schedule.</param>
    /// <param name="occurrence">The occurrence.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    Task SkippedAsync(RecurringTicketSchedule schedule, RecurringTicketOccurrence occurrence, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
