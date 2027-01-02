namespace CrestApps.OrchardCore.Tickets.Models;

/// <summary>
/// What a recurring ticket schedule did with an occurrence.
/// </summary>
/// <param name="ScheduleId">The schedule.</param>
/// <param name="Occurrence">The occurrence, a wall-clock time in the schedule's time zone.</param>
/// <param name="TicketId">The ticket opened, or <see langword="null"/> when none was.</param>
/// <param name="Skipped">Whether the occurrence was skipped because the previous ticket was still open.</param>
/// <param name="Errors">Why the ticket couldn't be opened, if it couldn't.</param>
public sealed record RecurringTicketOccurrence(string ScheduleId, DateTime Occurrence, string TicketId, bool Skipped, IReadOnlyList<string> Errors);
