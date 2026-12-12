using CrestApps.OrchardCore.Tickets.Models;

namespace CrestApps.OrchardCore.Tickets.Services;

/// <summary>
/// Runs recurring ticket schedules (<see cref="RecurringTicketSchedule"/>): each due occurrence opens one ticket from the
/// schedule's template, under a lock on the schedule, and never again for the same schedule and date.
/// </summary>
public interface IRecurringTicketService
{
    /// <summary>
    /// Runs the schedules whose next ticket is due.
    /// </summary>
    /// <param name="maxSchedules">The most schedules run at once; the rest wait for the next run.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What was done with each occurrence handled.</returns>
    Task<IReadOnlyList<RecurringTicketOccurrence>> RunDueAsync(int maxSchedules = 100, CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs one schedule: every occurrence whose ticket is due and not handled yet.
    /// </summary>
    /// <param name="scheduleId">The schedule.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What was done with each occurrence handled; none when another run holds the schedule.</returns>
    Task<IReadOnlyList<RecurringTicketOccurrence>> RunAsync(string scheduleId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sets a schedule's next occurrence from its rule, after its last handled occurrence (or from its start), so a
    /// changed rule, start or time zone takes effect. It doesn't save the schedule.
    /// </summary>
    /// <param name="schedule">The schedule.</param>
    void Plan(RecurringTicketSchedule schedule);

    /// <summary>
    /// Lists a schedule's next occurrences, for its editor.
    /// </summary>
    /// <param name="schedule">The schedule.</param>
    /// <param name="count">How many.</param>
    /// <returns>The occurrences, as wall-clock times in the schedule's time zone.</returns>
    IReadOnlyList<DateTime> Preview(RecurringTicketSchedule schedule, int count);
}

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
