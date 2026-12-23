using CrestApps.Core.Models;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.TimeTracker.Models;

/// <summary>
/// A group that time is totalled by, such as Payable, Billable, Break or Vacation. Each is a column of the time report.
/// </summary>
public sealed class TimeCategory : CatalogItem
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets a short code for exports, such as PAY.
    /// </summary>
    public string Code { get; set; }

    /// <summary>
    /// Gets or sets the color.
    /// </summary>
    public string Color { get; set; }

    /// <summary>
    /// Gets or sets where the column sits in the report; lower first.
    /// </summary>
    public int Position { get; set; }

    /// <summary>
    /// Gets or sets how a minute counts: 1 adds it as it is, 1.5 counts it half again (an overtime premium), 0.5 half.
    /// </summary>
    public decimal Factor { get; set; } = 1;

    /// <summary>
    /// Gets or sets whether it is in use.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets when it was made, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it last changed, in UTC.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }
}

/// <summary>
/// Something a person does while their time is tracked, such as Work, Break or Lunch.
/// </summary>
public sealed class TimeStage : CatalogItem
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets a short code for exports and integrations, such as WORK.
    /// </summary>
    public string Code { get; set; }

    /// <summary>
    /// Gets or sets the color.
    /// </summary>
    public string Color { get; set; }

    /// <summary>
    /// Gets or sets where it sits in lists and on the clock; lower first.
    /// </summary>
    public int Position { get; set; }

    /// <summary>
    /// Gets or sets the categories its time counts toward.
    /// </summary>
    public List<string> CategoryIds { get; set; } = [];

    /// <summary>
    /// Gets or sets whether people pick it themselves on their clock; others come only from integrations or managers.
    /// </summary>
    public bool SelfService { get; set; } = true;

    /// <summary>
    /// Gets or sets whether it is in use.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets when it was made, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it last changed, in UTC.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }
}

/// <summary>
/// A change made to a time entry after it was recorded, kept with it.
/// </summary>
public sealed class TimeEntryChange
{
    /// <summary>
    /// Gets or sets when it was changed, in UTC.
    /// </summary>
    public DateTime Utc { get; set; }

    /// <summary>
    /// Gets or sets who changed it.
    /// </summary>
    public string By { get; set; }

    /// <summary>
    /// Gets or sets why.
    /// </summary>
    public string Reason { get; set; }

    /// <summary>
    /// Gets or sets what it was before, such as "Work 09:00-12:00".
    /// </summary>
    public string Before { get; set; }
}

/// <summary>
/// A span of a person's time in one stage. An open entry has no end yet: the person is in that stage now.
/// </summary>
public sealed class TimeEntry : CatalogItem
{
    /// <summary>
    /// Gets or sets the person.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the person's user name, kept for lists.
    /// </summary>
    public string UserName { get; set; }

    /// <summary>
    /// Gets or sets the stage.
    /// </summary>
    public string StageId { get; set; }

    /// <summary>
    /// Gets or sets when it starts, in UTC.
    /// </summary>
    public DateTime StartUtc { get; set; }

    /// <summary>
    /// Gets or sets when it ends, in UTC, once it has.
    /// </summary>
    public DateTime? EndUtc { get; set; }

    /// <summary>
    /// Gets or sets where it came from, one of <see cref="TimeTrackerConstants.Sources"/>.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets what in the source it stands for, such as a time-off request.
    /// </summary>
    public string SourceRef { get; set; }

    /// <summary>
    /// Gets or sets the record the time counts against, such as the support agreement a ticket worked under when the
    /// time was logged; empty when it counts against nothing. It is set once, when the entry is created (see
    /// <see cref="Services.ITimeEntryChargeResolver"/>), so a later change to the source record never moves time already
    /// logged. Pieces of an entry that is cut around other time keep it.
    /// </summary>
    public RecordRef ChargedTo { get; set; }

    /// <summary>
    /// Gets or sets the entry this one is a piece of, when it was cut from it around other time, such as a break;
    /// <see langword="null"/> for an entry of its own. A piece that is cut again keeps the first entry, so what counts time
    /// by entry knows every piece as one.
    /// </summary>
    public string OriginId { get; set; }

    /// <summary>
    /// Gets or sets a note.
    /// </summary>
    public string Note { get; set; }

    /// <summary>
    /// Gets or sets the work role the time is done as, such as Technician (a Rates work role), which prices it. New time
    /// gets the person's default role (see <see cref="Services.ITimeEntryDefaultsProvider"/>); it can be changed on the
    /// entry. Empty means the person's default when the time is rated.
    /// </summary>
    public string WorkRoleId { get; set; }

    /// <summary>
    /// Gets or sets the time approval of the period this entry is in, once the period is submitted; empty while the
    /// period is open.
    /// </summary>
    public string ApprovalId { get; set; }

    /// <summary>
    /// Gets or sets where the entry is in its period's approval.
    /// </summary>
    public TimeEntryApprovalState ApprovalState { get; set; }

    /// <summary>
    /// Gets or sets the billable item that bills the entry's uncovered or overage minutes, once its approved period is
    /// posted and the entry has billed minutes; empty otherwise.
    /// </summary>
    public string PostedBillableItemId { get; set; }

    /// <summary>
    /// Gets or sets the <see cref="ExternalTimeClockInfo.Id"/> of the clock that keeps this entry, such as a time clock
    /// that records punches; <see langword="null"/> when it is kept here. A kept entry is corrected in that clock,
    /// which syncs it again.
    /// </summary>
    public string ManagedBy { get; set; }

    /// <summary>
    /// Gets or sets who recorded it.
    /// </summary>
    public string CreatedBy { get; set; }

    /// <summary>
    /// Gets or sets when it was recorded, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets the changes made to it since, oldest first.
    /// </summary>
    public List<TimeEntryChange> Changes { get; set; } = [];

    /// <summary>
    /// Gets or sets the invoice that billed this time to a customer, when one did. Billed time can't be changed or
    /// removed until the invoice lets it go (it is voided, or the line is taken off or credited).
    /// </summary>
    public string BilledInvoiceId { get; set; }

    /// <summary>
    /// Gets or sets the line of <see cref="BilledInvoiceId"/> that bills this time.
    /// </summary>
    public string BilledLineId { get; set; }

    /// <summary>
    /// Gets or sets when an invoice that billed this time last let it go, in UTC: until then nothing else could bill or count
    /// it, however long ago it was recorded. Pieces of an entry that is cut around other time keep it.
    /// </summary>
    public DateTime? ReleasedUtc { get; set; }

    /// <summary>
    /// Gets whether the person is still in it.
    /// </summary>
    public bool IsOpen => EndUtc is null;
}

/// <summary>
/// Where a time entry is in the approval of its period.
/// </summary>
public enum TimeEntryApprovalState
{
    /// <summary>
    /// Its period is open: the entry can be changed.
    /// </summary>
    Open,

    /// <summary>
    /// Its period is submitted for approval: the entry is locked.
    /// </summary>
    Submitted,

    /// <summary>
    /// Its period is approved: the entry is locked and is corrected by a reversal.
    /// </summary>
    Approved,

    /// <summary>
    /// Its approved period is posted: the entry is rated and its billable minutes are billable items.
    /// </summary>
    Posted,
}

/// <summary>
/// A person's clock now.
/// </summary>
public sealed class TimeTrackerStatus
{
    /// <summary>
    /// Gets or sets the person.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the entry they are in, if they are clocked in.
    /// </summary>
    public TimeEntry Open { get; set; }

    /// <summary>
    /// Gets whether they are clocked in.
    /// </summary>
    public bool IsClockedIn => Open is not null;
}

/// <summary>
/// Totals of one person, for a day or for the whole range.
/// </summary>
public sealed class TimeTotalsRow
{
    /// <summary>
    /// Gets or sets the person.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the person's user name.
    /// </summary>
    public string UserName { get; set; }

    /// <summary>
    /// Gets or sets the day, when totals are by day.
    /// </summary>
    public DateOnly? Date { get; set; }

    /// <summary>
    /// Gets or sets the minutes in each category, after its factor, by category.
    /// </summary>
    public Dictionary<string, decimal> MinutesByCategory { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets the minutes in each stage, by stage.
    /// </summary>
    public Dictionary<string, int> MinutesByStage { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets every tracked minute.
    /// </summary>
    public int TotalMinutes { get; set; }
}

/// <summary>
/// What time entries to list.
/// </summary>
public sealed class TimeEntryQuery
{
    /// <summary>
    /// Gets or sets the people, or <see langword="null"/> for everyone.
    /// </summary>
    public IReadOnlyCollection<string> UserIds { get; set; }

    /// <summary>
    /// Gets or sets the stage, if one.
    /// </summary>
    public string StageId { get; set; }

    /// <summary>
    /// Gets or sets the start of the range, in UTC.
    /// </summary>
    public DateTime? FromUtc { get; set; }

    /// <summary>
    /// Gets or sets the end of the range, in UTC.
    /// </summary>
    public DateTime? ToUtc { get; set; }

    /// <summary>
    /// Gets or sets what in the source the entries stand for, such as a ticket, if one.
    /// </summary>
    public string SourceRef { get; set; }

    /// <summary>
    /// Gets or sets where the entries come from, one of <see cref="TimeTrackerConstants.Sources"/>, if one.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets several records the entries stand for, such as the tickets a report reads, or <see langword="null"/>
    /// for any.
    /// </summary>
    public IReadOnlyCollection<string> SourceRefs { get; set; }

    /// <summary>
    /// Gets or sets the record the entries count against (<see cref="TimeEntry.ChargedTo"/>), or <see langword="null"/>
    /// for any.
    /// </summary>
    public RecordRef? ChargedTo { get; set; }

    /// <summary>
    /// Gets or sets the work role of the entries, or <see langword="null"/> for any.
    /// </summary>
    public string WorkRoleId { get; set; }

    /// <summary>
    /// Gets or sets where the entries are in their period's approval, or <see langword="null"/> for any.
    /// </summary>
    public TimeEntryApprovalState? ApprovalState { get; set; }
}

/// <summary>
/// The outcome of a change to someone's time.
/// </summary>
public sealed class TimeTrackerResult
{
    /// <summary>
    /// Gets or sets the entry as it is now.
    /// </summary>
    public TimeEntry Entry { get; set; }

    /// <summary>
    /// Gets or sets what stopped the change.
    /// </summary>
    public IReadOnlyList<string> Errors { get; set; } = [];

    /// <summary>
    /// Gets whether the change was made.
    /// </summary>
    public bool Succeeded => Errors.Count == 0;

    /// <summary>
    /// Makes a failed result.
    /// </summary>
    /// <param name="error">What stopped the change.</param>
    /// <returns>The result.</returns>
    public static TimeTrackerResult Fail(string error) => new() { Errors = [error] };
}

/// <summary>
/// What happened to a time entry, for observers.
/// </summary>
public enum TimeEntryChangeKind
{
    /// <summary>
    /// It was recorded.
    /// </summary>
    Created,

    /// <summary>
    /// It ended, when the person switched stage or clocked out.
    /// </summary>
    Ended,

    /// <summary>
    /// Someone changed it.
    /// </summary>
    Edited,

    /// <summary>
    /// Someone removed it.
    /// </summary>
    Deleted,
}

/// <summary>
/// Another clock that keeps a person's time, such as a time clock that records punches, and syncs it here.
/// </summary>
public sealed class ExternalTimeClockInfo
{
    /// <summary>
    /// Gets or sets its id, kept in <see cref="TimeEntry.ManagedBy"/>.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets its name, as people know it.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets where people clock in with it.
    /// </summary>
    public string Url { get; set; }

    /// <summary>
    /// Gets or sets where a manager corrects the time it keeps.
    /// </summary>
    public string ManageUrl { get; set; }

    /// <summary>
    /// Gets or sets the view component that shows the clock's own buttons on My Time, such as clocking in and
    /// starting a break; <see langword="null"/> to link to <see cref="Url"/> instead.
    /// </summary>
    public string ControlsViewComponent { get; set; }
}

/// <summary>
/// Entries another clock keeps for a person over a range, to replace the ones it kept there before.
/// </summary>
public sealed class TimeEntrySync
{
    /// <summary>
    /// Gets or sets the person.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the person's user name.
    /// </summary>
    public string UserName { get; set; }

    /// <summary>
    /// Gets or sets the clock's <see cref="ExternalTimeClockInfo.Id"/>.
    /// </summary>
    public string ManagedBy { get; set; }

    /// <summary>
    /// Gets or sets the source the entries are recorded with when they don't say.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets the start of the range, in UTC; entries touching the range are replaced.
    /// </summary>
    public DateTime FromUtc { get; set; }

    /// <summary>
    /// Gets or sets the end of the range, in UTC.
    /// </summary>
    public DateTime ToUtc { get; set; }

    /// <summary>
    /// Gets or sets whether the sync replaces only the time inside its range, such as the last minutes of a log it
    /// reads as it grows: the clock's entry running into the range ends at its start, or goes on when the range starts
    /// in the same stage. Otherwise every entry of the clock touching the range is replaced.
    /// </summary>
    public bool ReplacesRangeOnly { get; set; }

    /// <summary>
    /// Gets or sets the clocks whose entries this one's are kept over: theirs are cut around this clock's entries
    /// instead of this clock's around theirs, such as contact center states over the time clock's work.
    /// </summary>
    public IReadOnlyCollection<string> Overrides { get; set; } = [];

    /// <summary>
    /// Gets or sets what builds the entries, read under the person's lock so two syncs never write stale time. Each
    /// needs its stage and start; an entry with no end is the one the person is in now.
    /// </summary>
    public Func<CancellationToken, Task<IReadOnlyList<TimeEntry>>> BuildAsync { get; set; }
}
