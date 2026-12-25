using CrestApps.Core.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker.Models;

namespace CrestApps.OrchardCore.TimeTracker.Services;

/// <summary>
/// Tracks people's time: clocking in, switching stage, clocking out, and the edits managers make. A person's entries
/// never overlap, and every change runs under a lock per person.
/// </summary>
public interface ITimeTrackerService
{
    /// <summary>
    /// Gets a person's clock now.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The clock.</returns>
    Task<TimeTrackerStatus> GetStatusAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Puts a person in a stage from now: clocks them in, or ends the stage they are in and starts this one.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="userName">The person's user name, for lists.</param>
    /// <param name="stageId">The stage.</param>
    /// <param name="source">Where it came from, one of <see cref="TimeTrackerConstants.Sources"/>.</param>
    /// <param name="actor">Who did it.</param>
    /// <param name="sourceRef">What in the source it stands for, if anything.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome, with the new entry.</returns>
    Task<TimeTrackerResult> SwitchAsync(string userId, string userName, string stageId, string source, string actor, string sourceRef = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Clocks a person out: ends the stage they are in now.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="actor">Who did it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome, with the ended entry.</returns>
    Task<TimeTrackerResult> ClockOutAsync(string userId, string actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records an entry that has already ended, such as one a manager adds or approved time off.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="actor">Who adds it.</param>
    /// <param name="reason">Why, kept with it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    Task<TimeTrackerResult> AddAsync(TimeEntry entry, string actor, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records an entry that has already ended over the person's other time kept here, such as work logged on a record
    /// after the fact: the time it covers is cut around it (an entry it falls inside becomes two), so the person keeps
    /// one entry at a time and their total doesn't change. Time from the entry's own source and time another clock
    /// keeps are never cut; an entry overlapping them is refused. Each cut entry keeps what it was and the reason.
    /// </summary>
    /// <param name="entry">The entry, with its stage, start and end.</param>
    /// <param name="actor">Who records it.</param>
    /// <param name="reason">Why, kept with the entries it cuts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome, with the new entry.</returns>
    Task<TimeTrackerResult> InsertAsync(TimeEntry entry, string actor, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes an entry's stage, times or note; the change and the reason are kept with it.
    /// </summary>
    /// <param name="entryId">The entry.</param>
    /// <param name="stageId">The stage.</param>
    /// <param name="startUtc">The start, in UTC.</param>
    /// <param name="endUtc">The end, in UTC, or <see langword="null"/> to leave an open entry open.</param>
    /// <param name="note">The note.</param>
    /// <param name="actor">Who changes it.</param>
    /// <param name="reason">Why; required.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    Task<TimeTrackerResult> UpdateAsync(string entryId, string stageId, DateTime startUtc, DateTime? endUtc, string note, string actor, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes an entry.
    /// </summary>
    /// <param name="entryId">The entry.</param>
    /// <param name="actor">Who removes it.</param>
    /// <param name="reason">Why; required.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome, with the removed entry.</returns>
    Task<TimeTrackerResult> DeleteAsync(string entryId, string actor, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records the invoice line that bills an ended entry to a customer, or, with <see langword="null"/>, lets it go so it
    /// can be billed again. A billed entry can't be changed or removed. Time submitted for approval can't be billed this
    /// way: posting its period bills it, and posting skips time already billed here.
    /// </summary>
    /// <param name="entryId">The entry.</param>
    /// <param name="invoiceId">The invoice that bills it, or <see langword="null"/> to let it go.</param>
    /// <param name="lineId">The invoice's line.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    Task<TimeTrackerResult> SetBilledAsync(string entryId, string invoiceId, string lineId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes the work role an entry is done as; the change and the reason are kept with it.
    /// </summary>
    /// <param name="entryId">The entry.</param>
    /// <param name="workRoleId">The work role, or <see langword="null"/> for the person's default.</param>
    /// <param name="actor">Who changes it.</param>
    /// <param name="reason">Why; required.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    Task<TimeTrackerResult> SetWorkRoleAsync(string entryId, string workRoleId, string actor, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds an entry.
    /// </summary>
    /// <param name="entryId">The entry.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The entry, or <see langword="null"/>.</returns>
    Task<TimeEntry> FindAsync(string entryId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists entries that overlap a range, earliest first.
    /// </summary>
    /// <param name="query">What to list.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The entries.</returns>
    Task<IReadOnlyList<TimeEntry>> ListAsync(TimeEntryQuery query, CancellationToken cancellationToken = default);

    /// <summary>
    /// Totals people's time in a range by category and stage, for each person or for each person and day. An open
    /// entry counts up to now.
    /// </summary>
    /// <param name="query">The people and range.</param>
    /// <param name="timeZoneId">The time zone days are counted in, when by day.</param>
    /// <param name="byDay">Whether to total each day apart.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A row for each person, or for each person and day.</returns>
    Task<IReadOnlyList<TimeTotalsRow>> GetTotalsAsync(TimeEntryQuery query, string timeZoneId, bool byDay, CancellationToken cancellationToken = default);

    /// <summary>
    /// Replaces the entries another clock keeps for a person over a range with the ones it builds now. Entries that
    /// didn't change keep their ids; time kept here (a manager's entry, say) stays and the clock's entries are cut
    /// around it.
    /// </summary>
    /// <param name="sync">The person, the clock, the range and how to build the entries.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    Task<TimeTrackerResult> SyncAsync(TimeEntrySync sync, CancellationToken cancellationToken = default);
}

/// <summary>
/// Says when another clock keeps a person's time, such as a time clock that records punches. Their time is then
/// switched and corrected there, not here.
/// </summary>
public interface IExternalTimeClock
{
    /// <summary>
    /// Finds the clock that keeps a person's time.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The clock, or <see langword="null"/> when this clock does not keep their time.</returns>
    Task<ExternalTimeClockInfo> FindAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds a clock by its id.
    /// </summary>
    /// <param name="id">The id kept in <see cref="TimeEntry.ManagedBy"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The clock, or <see langword="null"/> when it isn't this one.</returns>
    Task<ExternalTimeClockInfo> FindByIdAsync(string id, CancellationToken cancellationToken = default);
}

/// <summary>
/// Says what record new time counts against, such as the support agreement of the ticket it was logged on. The time
/// tracker asks while it creates an entry that has a source, inside the same lock and save, and never again: time
/// already logged stays where it was charged when the source record changes later.
/// </summary>
public interface ITimeEntryChargeResolver
{
    /// <summary>
    /// Finds what an entry counts against.
    /// </summary>
    /// <param name="entry">The entry being created, with its <see cref="TimeEntry.Source"/> and
    /// <see cref="TimeEntry.SourceRef"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The record, or an empty reference when this resolver doesn't know the entry's source or it counts
    /// against nothing.</returns>
    Task<RecordRef> ResolveAsync(TimeEntry entry, CancellationToken cancellationToken = default);
}

/// <summary>
/// What a new time entry gets when it doesn't say: the work role and the stage.
/// </summary>
public sealed class TimeEntryDefaults
{
    /// <summary>
    /// Gets or sets the work role, or <see langword="null"/> when this provider has none.
    /// </summary>
    public string WorkRoleId { get; set; }

    /// <summary>
    /// Gets or sets the stage, or <see langword="null"/> when this provider has none.
    /// </summary>
    public string StageId { get; set; }
}

/// <summary>
/// Supplies what a new time entry gets when it doesn't say, such as the stage a ticket's desk records work in, or the
/// work role the person bills as. The time tracker asks every provider, lowest <see cref="Order"/> first, while it
/// creates an entry, and each value is taken from the first provider that has one: the module the time is logged on
/// (a ticket, a project task) comes before the person's own default. Register one with
/// <c>services.AddTimeEntryDefaultsProvider&lt;T&gt;()</c>.
/// </summary>
public interface ITimeEntryDefaultsProvider
{
    /// <summary>
    /// Gets the order the provider is asked in; lower first. Providers of the record the time is logged on use
    /// <see cref="TimeEntryDefaultsOrder.Subject"/>, providers of the person <see cref="TimeEntryDefaultsOrder.Person"/>.
    /// </summary>
    int Order { get; }

    /// <summary>
    /// Finds the defaults of an entry being created.
    /// </summary>
    /// <param name="entry">The entry, with its person, source and source ref.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The defaults this provider knows, or <see langword="null"/>.</returns>
    Task<TimeEntryDefaults> GetDefaultsAsync(TimeEntry entry, CancellationToken cancellationToken = default);
}

/// <summary>
/// The orders of <see cref="ITimeEntryDefaultsProvider"/>.
/// </summary>
public static class TimeEntryDefaultsOrder
{
    /// <summary>
    /// A provider of the record the time is logged on, such as a ticket or a project task.
    /// </summary>
    public const int Subject = 0;

    /// <summary>
    /// A provider of the person, such as their default work role.
    /// </summary>
    public const int Person = 100;
}

/// <summary>
/// A work role people can pick on a time entry.
/// </summary>
/// <param name="Id">The work role's id.</param>
/// <param name="Name">The name people see.</param>
/// <param name="Active">Whether it can be chosen for new time.</param>
public sealed record TimeEntryWorkRole(string Id, string Name, bool Active);

/// <summary>
/// Lists the work roles a time entry can be done as, for the entry editor; the module that owns work roles registers
/// it. Without one, entries have no work role field.
/// </summary>
public interface ITimeEntryWorkRoles
{
    /// <summary>
    /// Lists the work roles.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The work roles, by name.</returns>
    Task<IReadOnlyList<TimeEntryWorkRole>> ListAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Says when a person's time in a span may not change, such as when its period is submitted or approved. The time
/// tracker asks every lock before it adds, inserts, changes or removes time kept here.
/// </summary>
public interface ITimeEntryLock
{
    /// <summary>
    /// Finds why a person's time in a span may not change.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="startUtc">The start of the span, in UTC.</param>
    /// <param name="endUtc">The end of the span, in UTC.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Why, for the person who tried, or <see langword="null"/> when it may change.</returns>
    Task<string> FindLockAsync(string userId, DateTime startUtc, DateTime endUtc, CancellationToken cancellationToken = default);
}

/// <summary>
/// Checks one time entry before the time tracker keeps it, whichever page, API or tool it comes from, such as a feature
/// refusing time on a record of its own that no longer takes time (a closed project). The time tracker asks every
/// validator before it adds, inserts, changes or starts an entry.
/// </summary>
public interface ITimeEntryValidator
{
    /// <summary>
    /// Finds why an entry may not be kept as it is.
    /// </summary>
    /// <param name="entry">The entry, as it would be kept.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Why, for the person who tried, or <see langword="null"/> when it may be kept.</returns>
    Task<string> ValidateAsync(TimeEntry entry, CancellationToken cancellationToken = default);
}

/// <summary>
/// Hears about every change to a time entry after it is made, such as to record it in the Audit Trail.
/// </summary>
public interface ITimeEntryObserver
{
    /// <summary>
    /// Called after a change.
    /// </summary>
    /// <param name="kind">What happened.</param>
    /// <param name="entry">The entry as it is now (as it was, when deleted).</param>
    /// <param name="before">What it was before an edit, as text, or <see langword="null"/>.</param>
    /// <param name="actor">Who did it.</param>
    /// <param name="reason">Why, if given.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task OnChangedAsync(TimeEntryChangeKind kind, TimeEntry entry, string before, string actor, string reason, CancellationToken cancellationToken = default);
}

/// <summary>
/// Manages time stages.
/// </summary>
public interface ITimeStageManager : ICatalogManager<TimeStage>
{
}

/// <summary>
/// Manages time categories.
/// </summary>
public interface ITimeCategoryManager : ICatalogManager<TimeCategory>
{
}
