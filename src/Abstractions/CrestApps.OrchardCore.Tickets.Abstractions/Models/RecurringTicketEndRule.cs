namespace CrestApps.OrchardCore.Tickets.Models;

/// <summary>
/// When a recurring ticket schedule ends.
/// </summary>
public enum RecurringTicketEndRule
{
    /// <summary>
    /// It runs until it is turned off.
    /// </summary>
    Never,

    /// <summary>
    /// Its last occurrence is on or before <see cref="RecurringTicketSchedule.EndsOn"/>.
    /// </summary>
    OnDate,

    /// <summary>
    /// It has <see cref="RecurringTicketSchedule.EndAfterOccurrences"/> occurrences.
    /// </summary>
    AfterOccurrences,
}
