using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Services;

/// <summary>
/// Gives an agreement the cost of the approved time charged to it, whatever it was logged on (tickets, project tasks,
/// work orders or nothing): each entry once, at the cost rate it was approved at, on the day it started in the person's
/// time zone. That is the day its billable item has too, so its cost and what it brought in fall in the same period.
/// Time not approved yet costs nothing here.
/// </summary>
internal sealed class TimeAgreementProfitabilitySource : IAgreementProfitabilitySource
{
    private readonly Lazy<ITimeTrackerService> _tracker;
    private readonly Lazy<ITimeApprovalService> _approvals;
    private readonly IRateResolver _rates;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeAgreementProfitabilitySource"/> class. The time tracker is
    /// resolved when the time is read, as its charge resolvers read agreements.
    /// </summary>
    public TimeAgreementProfitabilitySource(Lazy<ITimeTrackerService> tracker, Lazy<ITimeApprovalService> approvals, IRateResolver rates)
    {
        _tracker = tracker;
        _approvals = approvals;
        _rates = rates;
    }

    /// <inheritdoc/>
    public async Task ContributeAsync(Agreement agreement, AgreementProfitabilityInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);
        ArgumentNullException.ThrowIfNull(input);

        var charged = new RecordRef(AgreementsConstants.RecordKind, agreement.ItemId);

        // Two days more on each side than the period in UTC, as the day of an entry is one of its person's time zone.
        var entries = await _tracker.Value.ListAsync(new TimeEntryQuery
        {
            ChargedTo = charged,
            FromUtc = Shift(input.PeriodStart, -2),
            ToUtc = Shift(input.PeriodEnd, 2),
        }, cancellationToken);
        var costs = new TimeEntryCosts(_approvals.Value, _rates);

        foreach (var entry in entries)
        {
            var minutes = TimeEntryCosts.CostedMinutes(entry);

            if (minutes <= 0)
            {
                continue;
            }

            var day = await costs.ApprovalOfAsync(entry, cancellationToken) is { TimeZoneId.Length: > 0 } approval
                ? TimeApprovalDays.DayOf(entry.StartUtc, approval.TimeZoneId)
                : AgreementPeriods.DayOf(agreement, entry.StartUtc);

            if (day < input.PeriodStart || day > input.PeriodEnd)
            {
                continue;
            }

            var (rate, currency) = await costs.CostRateOfAsync(entry, default, charged, input.Currency, cancellationToken);

            input.Currency ??= currency;
            input.Time.Add(new ProfitabilityTime(day, minutes, rate, currency ?? input.Currency));
        }
    }

    private static DateTime? Shift(DateOnly day, int days)
        => day.DayNumber + days < DateOnly.MinValue.DayNumber || day.DayNumber + days > DateOnly.MaxValue.DayNumber
            ? null
            : DateTime.SpecifyKind(day.AddDays(days).ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
}
