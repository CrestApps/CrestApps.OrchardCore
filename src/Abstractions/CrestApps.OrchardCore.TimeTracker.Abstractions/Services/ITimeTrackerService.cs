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
