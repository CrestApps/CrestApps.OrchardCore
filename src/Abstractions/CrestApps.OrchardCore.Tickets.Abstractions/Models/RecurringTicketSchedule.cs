using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Tickets.Models;

/// <summary>
/// Opens a ticket from a template on a schedule, such as the monthly server check of an account: a recurrence rule in a
/// time zone, where the tickets go, how many days before each occurrence they open, when the schedule ends and what
/// happens when the previous occurrence's ticket is still open. Each occurrence opens one ticket at most, however often
/// the schedule is run.
/// </summary>
public sealed class RecurringTicketSchedule : CatalogItem, ITicketSettingsRecord
{
    /// <summary>
    /// Gets or sets the schedule's name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the template each occurrence's ticket is opened from.
    /// </summary>
    public string TemplateId { get; set; }

    /// <summary>
    /// Gets or sets the recurrence rule, an RFC 5545 RRULE such as <c>FREQ=MONTHLY;BYMONTHDAY=1</c>.
    /// </summary>
    public string RecurrenceRule { get; set; }

    /// <summary>
    /// Gets or sets the first occurrence's day, in <see cref="TimeZoneId"/>.
    /// </summary>
    public DateOnly StartsOn { get; set; }

    /// <summary>
    /// Gets or sets the time of day of every occurrence, in <see cref="TimeZoneId"/>; occurrences keep it across
    /// daylight-saving changes.
    /// </summary>
    public TimeOnly TimeOfDay { get; set; } = new(9, 0);

    /// <summary>
    /// Gets or sets the IANA time zone of the occurrences, such as <c>America/New_York</c>; empty uses the site's.
    /// </summary>
    public string TimeZoneId { get; set; }

    /// <summary>
    /// Gets or sets the account the tickets are for.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets the desk the tickets go to; empty uses the template's.
    /// </summary>
    public string DeskId { get; set; }

    /// <summary>
    /// Gets or sets the team the tickets go to; empty uses the template's.
    /// </summary>
    public string TeamId { get; set; }

    /// <summary>
    /// Gets or sets the staff user the tickets are assigned to; empty leaves it to assignment.
    /// </summary>
    public string AssigneeId { get; set; }

    /// <summary>
    /// Gets or sets how many days before each occurrence its ticket opens.
    /// </summary>
    public int LeadDays { get; set; }

    /// <summary>
    /// Gets or sets when the schedule ends.
    /// </summary>
    public RecurringTicketEndRule EndRule { get; set; }

    /// <summary>
    /// Gets or sets the last day of the schedule, with <see cref="RecurringTicketEndRule.OnDate"/>.
    /// </summary>
    public DateOnly? EndsOn { get; set; }

    /// <summary>
    /// Gets or sets how many occurrences the schedule has, with <see cref="RecurringTicketEndRule.AfterOccurrences"/>.
    /// </summary>
    public int? EndAfterOccurrences { get; set; }

    /// <summary>
    /// Gets or sets what happens to an occurrence while the ticket of the previous one is still open.
    /// </summary>
    public RecurringTicketWhenPreviousOpen WhenPreviousOpen { get; set; }

    /// <summary>
    /// Gets or sets whether the schedule opens tickets.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets the next occurrence not handled yet, a wall-clock time in <see cref="TimeZoneId"/>, or
    /// <see langword="null"/> when the schedule has ended.
    /// </summary>
    public DateTime? NextOccurrence { get; set; }

    /// <summary>
    /// Gets or sets when the next occurrence's ticket opens, in UTC (<see cref="LeadDays"/> before it), or
    /// <see langword="null"/> when the schedule has ended.
    /// </summary>
    public DateTime? NextRunUtc { get; set; }

    /// <summary>
    /// Gets or sets the last occurrence handled (a ticket opened or skipped), a wall-clock time in
    /// <see cref="TimeZoneId"/>. An occurrence at or before it is never handled again.
    /// </summary>
    public DateTime? LastOccurrence { get; set; }

    /// <summary>
    /// Gets or sets the ticket opened for the last occurrence that opened one.
    /// </summary>
    public string LastTicketId { get; set; }

    /// <summary>
    /// Gets or sets how many occurrences were handled.
    /// </summary>
    public int OccurrenceCount { get; set; }

    /// <summary>
    /// Gets or sets when it was created, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it last changed, in UTC.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }
}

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

/// <summary>
/// What a recurring ticket schedule does with an occurrence while the previous occurrence's ticket is still open.
/// </summary>
public enum RecurringTicketWhenPreviousOpen
{
    /// <summary>
    /// It opens the occurrence's ticket anyway.
    /// </summary>
    Create,

    /// <summary>
    /// It skips the occurrence.
    /// </summary>
    Skip,
}

/// <summary>
/// What a recurring ticket schedule did with an occurrence.
/// </summary>
/// <param name="ScheduleId">The schedule.</param>
/// <param name="Occurrence">The occurrence, a wall-clock time in the schedule's time zone.</param>
/// <param name="TicketId">The ticket opened, or <see langword="null"/> when none was.</param>
/// <param name="Skipped">Whether the occurrence was skipped because the previous ticket was still open.</param>
/// <param name="Errors">Why the ticket couldn't be opened, if it couldn't.</param>
public sealed record RecurringTicketOccurrence(string ScheduleId, DateTime Occurrence, string TicketId, bool Skipped, IReadOnlyList<string> Errors);
