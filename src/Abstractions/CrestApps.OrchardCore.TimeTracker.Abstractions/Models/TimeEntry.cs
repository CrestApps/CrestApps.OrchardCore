using CrestApps.Core.Models;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.TimeTracker.Models;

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
