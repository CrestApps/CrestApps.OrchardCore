using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.TimeTracker.Core.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using CrestApps.OrchardCore.YesSql.Core.Locking;
using YesSql;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Services;

/// <summary>
/// Reads and changes the time of approval periods: which entries are a period's, their minutes, and their lock.
/// </summary>
internal sealed class TimeApprovalTime
{
    // A day has at most 24 hours of a person's time (25 on the day clocks go back, which the day's own length allows).
    private const double MinutesInDay = 24 * 60;

    private readonly ITimeTrackerService _tracker;
    private readonly TimeEntryStore _entries;
    private readonly TimeStageBilling _billing;
    private readonly TimeEntryLockBypass _bypass;
    private readonly ISession _session;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeApprovalTime"/> class.
    /// </summary>
    public TimeApprovalTime(
        ITimeTrackerService tracker,
        TimeEntryStore entries,
        TimeStageBilling billing,
        TimeEntryLockBypass bypass,
        ISession session)
    {
        _tracker = tracker;
        _entries = entries;
        _billing = billing;
        _bypass = bypass;
        _session = session;
    }

    /// <summary>
    /// Gets whether another approval holds an entry: it was submitted or approved in a period that overlaps this one.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="approvalId">This approval.</param>
    /// <returns><see langword="true"/> when the entry is another approval's.</returns>
    public static bool IsHeldByAnother(TimeEntry entry, string approvalId)
        => entry.ApprovalState != TimeEntryApprovalState.Open
            && !string.IsNullOrEmpty(entry.ApprovalId)
            && !string.Equals(entry.ApprovalId, approvalId, StringComparison.Ordinal);

    /// <summary>
    /// Gets whether an entry of the period's span is the approval's: no other approval holds it, and while the period is
    /// locked, none held it when the period was submitted.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="approval">The approval.</param>
    /// <returns><see langword="true"/> when the entry is the approval's.</returns>
    public static bool BelongsTo(TimeEntry entry, TimeApproval approval)
        => !IsHeldByAnother(entry, approval.ItemId) && !IsLeftOut(entry, approval);

    /// <summary>
    /// Gets whether a locked period leaves an entry out: another approval held it when the period was submitted.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="approval">The approval.</param>
    /// <returns><see langword="true"/> when the entry is left out.</returns>
    public static bool IsLeftOut(TimeEntry entry, TimeApproval approval)
        => approval.IsLocked
            && !string.Equals(entry.ApprovalId, approval.ItemId, StringComparison.Ordinal)
            && approval.LeftOutEntryIds.Contains(entry.ItemId);

    /// <summary>
    /// Takes the entries that are the approval's from those of its span.
    /// </summary>
    /// <param name="entries">The entries of the span.</param>
    /// <param name="approval">The approval.</param>
    /// <returns>The approval's entries.</returns>
    public static IReadOnlyList<TimeEntry> OwnOf(IReadOnlyList<TimeEntry> entries, TimeApproval approval)
        => [.. entries.Where(entry => BelongsTo(entry, approval))];

    /// <summary>
    /// Lists every entry of the person that starts in the period.
    /// </summary>
    /// <param name="approval">The approval.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The entries, those another approval holds included.</returns>
    public async Task<IReadOnlyList<TimeEntry>> ListSpanAsync(TimeApproval approval, CancellationToken cancellationToken = default)
        => [.. (await _tracker.ListAsync(new TimeEntryQuery { UserIds = [approval.UserId], FromUtc = approval.PeriodStartUtc, ToUtc = approval.PeriodEndUtc }, cancellationToken))
            .Where(entry => entry.StartUtc >= approval.PeriodStartUtc && entry.StartUtc < approval.PeriodEndUtc)];

    /// <summary>
    /// Lists the period's time, without what another approval holds.
    /// </summary>
    /// <param name="approval">The approval.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The entries.</returns>
    public async Task<IReadOnlyList<TimeEntry>> ListAsync(TimeApproval approval, CancellationToken cancellationToken = default)
        => OwnOf(await ListSpanAsync(approval, cancellationToken), approval);

    /// <summary>
    /// Lists the period's time as it is stored, inside a locked change.
    /// </summary>
    /// <param name="work">The locked change.</param>
    /// <param name="approval">The approval.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The entries.</returns>
    public async Task<IReadOnlyList<TimeEntry>> ListFreshAsync(LockedChange work, TimeApproval approval, CancellationToken cancellationToken = default)
        => OwnOf(await work.ReadFreshListAsync(() => ListSpanAsync(approval, cancellationToken), TimeTrackerConstants.CollectionName), approval);

    /// <summary>
    /// Lists the period's time as it is stored, letting go of copies read before.
    /// </summary>
    /// <param name="approval">The approval.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The entries.</returns>
    public async Task<IReadOnlyList<TimeEntry>> ListCommittedAsync(TimeApproval approval, CancellationToken cancellationToken = default)
    {
        foreach (var entry in await ListSpanAsync(approval, cancellationToken))
        {
            _session.Detach(entry, TimeTrackerConstants.CollectionName);
        }

        return await ListAsync(approval, cancellationToken);
    }

    /// <summary>
    /// Counts the minutes of a period's ended time, all and billable, on its approval.
    /// </summary>
    /// <param name="approval">The approval.</param>
    /// <param name="entries">The period's time.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    public async Task CountAsync(TimeApproval approval, IReadOnlyList<TimeEntry> entries, CancellationToken cancellationToken = default)
    {
        var total = 0d;
        var billable = 0;

        foreach (var entry in entries.Where(entry => !entry.IsOpen))
        {
            total += MinutesOf(entry);

            if (await _billing.IsBillableAsync(entry, cancellationToken))
            {
                billable += (int)Math.Round(MinutesOf(entry));
            }
        }

        approval.TotalMinutes = (int)Math.Round(total);
        approval.BillableMinutes = billable;
    }

    /// <summary>
    /// Marks entries as an approval's, or opens them again.
    /// </summary>
    /// <param name="entries">The entries.</param>
    /// <param name="approvalId">The approval that holds them; <see langword="null"/> opens them.</param>
    /// <param name="state">Their new state.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    public async Task StampAsync(IReadOnlyList<TimeEntry> entries, string approvalId, TimeEntryApprovalState state, CancellationToken cancellationToken = default)
    {
        foreach (var entry in entries)
        {
            if (entry.ApprovalState == state && string.Equals(entry.ApprovalId, approvalId, StringComparison.Ordinal))
            {
                continue;
            }

            entry.ApprovalId = approvalId;
            entry.ApprovalState = state;
            await _entries.UpdateAsync(entry, cancellationToken);
        }
    }

    /// <summary>
    /// Corrects an approved entry through the time tracker, past the lock of its period.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="reversal">The correction.</param>
    /// <param name="actorName">Who corrects it.</param>
    /// <param name="reason">Why, for the entry's history.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The time tracker's answer.</returns>
    public async Task<TimeTrackerResult> CorrectAsync(TimeEntry entry, TimeEntryReversal reversal, string actorName, string reason, CancellationToken cancellationToken = default)
    {
        using (_bypass.Allow(entry.UserId))
        {
            var result = await _tracker.UpdateAsync(entry.ItemId, reversal.StageId ?? entry.StageId, reversal.StartUtc, reversal.EndUtc ?? entry.EndUtc, reversal.Note, actorName, reason, cancellationToken);

            if (result.Succeeded && !string.Equals(result.Entry.WorkRoleId, reversal.WorkRoleId, StringComparison.Ordinal) && reversal.WorkRoleId is not null)
            {
                result = await _tracker.SetWorkRoleAsync(entry.ItemId, reversal.WorkRoleId, actorName, reason, cancellationToken);
            }

            return result;
        }
    }

    /// <summary>
    /// Finds the entry with an id.
    /// </summary>
    /// <param name="entryId">The entry.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The entry, or <see langword="null"/>.</returns>
    public Task<TimeEntry> FindAsync(string entryId, CancellationToken cancellationToken = default)
        => _tracker.FindAsync(entryId, cancellationToken);

    /// <summary>
    /// Finds the first local day with more than 24 hours of time, or the day of an entry longer than 24 hours.
    /// </summary>
    /// <param name="entries">The entries.</param>
    /// <param name="timeZoneId">The period's time zone.</param>
    /// <returns>The day, or <see langword="null"/>.</returns>
    public static DateOnly? FindOverDay(IReadOnlyList<TimeEntry> entries, string timeZoneId)
    {
        var byDay = new Dictionary<DateOnly, double>();

        foreach (var entry in entries.Where(entry => entry.EndUtc is not null))
        {
            if (MinutesOf(entry) > MinutesInDay)
            {
                return TimeApprovalDays.DayOf(entry.StartUtc, timeZoneId);
            }

            foreach (var (day, minutes) in TimeApprovalDays.MinutesByDay(entry.StartUtc, entry.EndUtc.Value, timeZoneId))
            {
                byDay[day] = byDay.GetValueOrDefault(day) + minutes;
            }
        }

        foreach (var (day, minutes) in byDay.OrderBy(pair => pair.Key))
        {
            var length = (TimeApprovalDays.StartUtc(day.AddDays(1), timeZoneId) - TimeApprovalDays.StartUtc(day, timeZoneId)).TotalMinutes;

            if (minutes > Math.Max(MinutesInDay, length))
            {
                return day;
            }
        }

        return null;
    }

    /// <summary>
    /// Makes a fingerprint of the period's time, so a request about time that changed since is replaced.
    /// </summary>
    /// <param name="entries">The period's time.</param>
    /// <returns>The fingerprint.</returns>
    public static string Fingerprint(IReadOnlyList<TimeEntry> entries)
    {
        var text = string.Join(';', entries.OrderBy(entry => entry.ItemId, StringComparer.Ordinal).Select(entry => string.Create(CultureInfo.InvariantCulture, $"{entry.ItemId}:{entry.StageId}:{entry.StartUtc.Ticks}:{entry.EndUtc?.Ticks}")));

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
    }

    private static double MinutesOf(TimeEntry entry)
        => entry.EndUtc is { } end ? (end - entry.StartUtc).TotalMinutes : 0;
}
