using CrestApps.OrchardCore.TimeTracker.Approvals.ViewModels;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Services;

/// <summary>
/// Reads a person's period of time by day, in the period's time zone, for My Week and the time approval's page.
/// </summary>
internal sealed class TimeApprovalPeriodReader
{
    private readonly ITimeTrackerService _tracker;
    private readonly TimeStageBilling _billing;
    private readonly IClock _clock;

    public TimeApprovalPeriodReader(ITimeTrackerService tracker, TimeStageBilling billing, IClock clock)
    {
        _tracker = tracker;
        _billing = billing;
        _clock = clock;
    }

    /// <summary>
    /// Reads the days of a period: every day, with the entries that start on it. With an approval, without the entries
    /// another approval holds, whose period overlaps this one.
    /// </summary>
    public async Task<(IList<TimeApprovalDay> Days, int TotalMinutes, int BillableMinutes)> ReadAsync(string userId, DateOnly start, DateOnly end, string timeZoneId, string approvalId = null, CancellationToken cancellationToken = default)
    {
        var fromUtc = TimeApprovalDays.StartUtc(start, timeZoneId);
        var toUtc = TimeApprovalDays.StartUtc(end.AddDays(1), timeZoneId);
        var entries = (await _tracker.ListAsync(new TimeEntryQuery { UserIds = [userId], FromUtc = fromUtc, ToUtc = toUtc }, cancellationToken))
            .Where(entry => entry.StartUtc >= fromUtc && entry.StartUtc < toUtc && (approvalId is null || !TimeApprovalService.IsHeldByAnother(entry, approvalId)))
            .ToList();
        var days = new List<TimeApprovalDay>();

        for (var day = start; day <= end; day = day.AddDays(1))
        {
            days.Add(new TimeApprovalDay { Date = day });
        }

        var total = 0;
        var billable = 0;
        var now = _clock.UtcNow;

        foreach (var entry in entries)
        {
            var stage = await _billing.FindAsync(entry.StageId, cancellationToken);
            var isBillable = await _billing.IsBillableAsync(entry.StageId, cancellationToken);
            var minutes = (int)Math.Round(((entry.EndUtc ?? now) - entry.StartUtc).TotalMinutes);
            var date = TimeApprovalDays.DayOf(entry.StartUtc, timeZoneId);

            if (days.FirstOrDefault(candidate => candidate.Date == date) is not { } day)
            {
                continue;
            }

            day.Entries.Add(new TimeApprovalEntryRow
            {
                Entry = entry,
                StageName = stage?.Name,
                StageColor = stage?.Color,
                Billable = isBillable,
                Start = TimeApprovalDays.Local(entry.StartUtc, timeZoneId),
                End = entry.EndUtc is { } endUtc ? TimeApprovalDays.Local(endUtc, timeZoneId) : null,
                Minutes = minutes,
            });
            day.Minutes += minutes;
            total += minutes;

            if (isBillable)
            {
                billable += minutes;
            }
        }

        return (days, total, billable);
    }
}
