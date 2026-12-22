using System.Text.Json;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// Closes the periods of agreements' entitlements that are over: each is kept on the agreement with the terms it had and
/// how it stood (<see cref="AgreementClosedPeriod"/>), and never computed again.
/// </summary>
internal sealed class AgreementPeriodCloser
{
    /// <summary>
    /// How many days after its end a period still counts the work logged for it.
    /// </summary>
    public const int DaysForLateWork = 3;

    private readonly IEnumerable<IAgreementUsageProvider> _providers;
    private readonly IEnumerable<IAgreementShapeState> _shapeStates;
    private readonly AgreementStore _store;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    // The shape state is the module's; an agreement kept without it, as in a test, has nothing left to verify.
    public AgreementPeriodCloser(IEnumerable<IAgreementUsageProvider> providers, IEnumerable<IAgreementShapeState> shapeStates, AgreementStore store, IClock clock, ILogger<AgreementPeriodCloser> logger)
    {
        _providers = providers;
        _shapeStates = shapeStates;
        _store = store;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// Closes the periods that ended long enough ago for late work to be logged, and settles an agreement that ended once
    /// its last period is closed. The caller saves the agreement.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The periods closed.</returns>
    public async Task<IReadOnlyList<AgreementClosedPeriod>> CloseDueAsync(Agreement agreement, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        if (agreement.PeriodsSettled || agreement.Status is AgreementStatus.Draft or AgreementStatus.PendingSignature || !await IsVerifiedAsync())
        {
            return [];
        }

        var through = AgreementPeriods.DayOf(agreement, _clock.UtcNow).AddDays(-1 - DaysForLateWork);
        var lastDay = AgreementPeriods.LastDayOf(agreement);
        var ended = agreement.Status is AgreementStatus.Expired or AgreementStatus.Canceled or AgreementStatus.Renewed;

        // One that ended before the site kept closed periods has nothing anyone waits for.
        if (ended && (lastDay is null || lastDay < await HistoryEndsAsync(agreement)))
        {
            agreement.PeriodsSettled = true;

            return [];
        }

        var closed = await CloseAsync(agreement, agreement, through, cancellationToken);

        agreement.PeriodsSettled = ended && lastDay <= through;

        return closed;
    }

    /// <summary>
    /// Closes the periods that ended by a day, with the terms the agreement had.
    /// </summary>
    /// <param name="agreement">The agreement, which keeps the closed periods.</param>
    /// <param name="terms">The agreement with the terms to close them with: itself, or as it was before a change.</param>
    /// <param name="through">The last day a period to close ends on.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The periods closed, the earliest first.</returns>
    public async Task<IReadOnlyList<AgreementClosedPeriod>> CloseAsync(Agreement agreement, Agreement terms, DateOnly through, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);
        ArgumentNullException.ThrowIfNull(terms);

        agreement.ClosedPeriods ??= [];
        terms.ClosedPeriods = agreement.ClosedPeriods;
        var entitlements = AgreementBalanceService.EntitlementsOf(terms);

        if (entitlements.Count == 0 || !entitlements.Any(entitlement => HasDue(terms, entitlement, through)) || !await IsVerifiedAsync())
        {
            return [];
        }

        return await CloseAsync(agreement, terms, entitlements, through, _ => true, cancellationToken);
    }

    /// <summary>
    /// Closes the open period of each entitlement a change of terms removed, or gives for another period, at the change:
    /// what was used of it stays with it. One replaced by another of its unit closes the day before that one counts from.
    /// </summary>
    /// <param name="agreement">The agreement, changed, which keeps the closed periods.</param>
    /// <param name="terms">The agreement as it was before the change.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The periods closed, the earliest first.</returns>
    public async Task<IReadOnlyList<AgreementClosedPeriod>> CloseReplacedAsync(Agreement agreement, Agreement terms, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);
        ArgumentNullException.ThrowIfNull(terms);

        var before = AgreementBalanceService.EntitlementsOf(terms);
        var after = AgreementBalanceService.EntitlementsOf(agreement);
        var today = AgreementPeriods.DayOf(terms, _clock.UtcNow);
        var cutoffs = before
            .Select((entitlement, index) => (Index: index, Day: CutoffOf(entitlement, before, after, agreement.StartDate, today)))
            .Where(item => item.Day is not null)
            .ToList();

        if (cutoffs.Count == 0 || !await IsVerifiedAsync())
        {
            return [];
        }

        agreement.ClosedPeriods ??= [];
        var closed = new List<AgreementClosedPeriod>();

        foreach (var group in cutoffs.GroupBy(item => item.Day.Value).OrderBy(group => group.Key))
        {
            // The entitlements stood until that day, as if the agreement had ended then.
            var until = JsonSerializer.Deserialize<Agreement>(JsonSerializer.Serialize(terms));
            until.ClosedPeriods = agreement.ClosedPeriods;
            until.EndDate = terms.EndDate < group.Key ? terms.EndDate : group.Key;
            var entitlements = AgreementBalanceService.EntitlementsOf(until);
            var indexes = group.Select(item => item.Index).ToHashSet();

            if (indexes.Any(index => HasDue(until, entitlements[index], group.Key)))
            {
                closed.AddRange(await CloseAsync(agreement, until, entitlements, group.Key, indexes.Contains, cancellationToken));
            }
        }

        return [.. closed.OrderBy(period => period.Start).ThenBy(period => period.Order)];
    }

    // The last day an entitlement gave something, when a change ends it; null when it goes on.
    private static DateOnly? CutoffOf(AgreementEntitlement entitlement, IReadOnlyList<AgreementEntitlement> before, IReadOnlyList<AgreementEntitlement> after, DateOnly agreementStart, DateOnly today)
    {
        static bool IsSame(AgreementEntitlement first, AgreementEntitlement second)
            => first.Kind == second.Kind && string.Equals(first.Id, second.Id, StringComparison.Ordinal);

        if (after.FirstOrDefault(candidate => IsSame(candidate, entitlement)) is { } same)
        {
            return same.Period == entitlement.Period || same.Period == EntitlementPeriod.Term
                ? null
                : EntitlementCalculator.CalendarPeriodOf(same.Period, today).Start.AddDays(-1);
        }

        var others = after.Where(candidate => UnitOf(candidate.Kind) == UnitOf(entitlement.Kind)).ToList();
        var added = others.Where(candidate => !before.Any(earlier => IsSame(earlier, candidate))).ToList();

        if (added.Count > 0)
        {
            var last = added.Min(candidate => candidate.From ?? agreementStart).AddDays(-1);

            return last < today ? last : today;
        }

        // Another that was there already takes today's usage.
        return others.Count > 0 ? today.AddDays(-1) : today;
    }

    // Hours and unlimited work both take time.
    private static AgreementUsageUnit UnitOf(EntitlementKind kind)
        => kind switch
        {
            EntitlementKind.Money => AgreementUsageUnit.Money,
            EntitlementKind.Incidents => AgreementUsageUnit.Incidents,
            _ => AgreementUsageUnit.Minutes,
        };

    private async Task<IReadOnlyList<AgreementClosedPeriod>> CloseAsync(Agreement agreement, Agreement terms, IReadOnlyList<AgreementEntitlement> entitlements, DateOnly through, Func<int, bool> closes, CancellationToken cancellationToken)
    {
        var closed = new List<AgreementClosedPeriod>();
        var history = await HistoryEndsAsync(agreement);
        var results = await AgreementBalanceService.CalculateAsync(terms, entitlements, through, _clock.UtcNow, _providers, _logger, closing: true, cancellationToken);

        for (var i = 0; i < results.Count; i++)
        {
            if (!closes(i))
            {
                continue;
            }

            foreach (var period in results[i].Result.Closable.Where(period => period.Start <= period.End && period.End <= through))
            {
                period.Order = i;
                period.ClosedUtc = _clock.UtcNow;
                period.IsHistory = period.End < history;

                foreach (var late in period.LateUsage)
                {
                    agreement.ClosedPeriods.Find(earlier => string.Equals(earlier.Id, late.PeriodId, StringComparison.Ordinal))?.CountedLater += late.Amount;
                }

                closed.Add(period);
            }
        }

        agreement.ClosedPeriods.AddRange(closed);

        return [.. closed.OrderBy(period => period.Start).ThenBy(period => period.Order)];
    }

    // Whether the first open period of an entitlement ended by a day, so the usage is read only when one closes.
    private static bool HasDue(Agreement agreement, AgreementEntitlement entitlement, DateOnly through)
    {
        var lastDay = AgreementPeriods.LastDayOf(agreement);
        var start = entitlement.From is { } from && from > agreement.StartDate ? from : agreement.StartDate;

        if ((agreement.ClosedPeriods ?? []).Where(period => AgreementBalanceService.IsOf(period, entitlement)).Select(period => (DateOnly?)period.End).Max() is { } closed && closed >= start)
        {
            start = closed.AddDays(1);
        }

        if (start > through || lastDay < start)
        {
            return false;
        }

        var end = entitlement.Period == EntitlementPeriod.Term ? lastDay : EntitlementCalculator.CalendarPeriodOf(entitlement.Period, start).End;

        return end <= through || lastDay <= through;
    }

    // The first day whose periods are the site's to tell about: the agreement was here, and so were closed periods. A
    // renewal was here since the first version was, however late it was made.
    private async Task<DateOnly> HistoryEndsAsync(Agreement agreement)
    {
        var kept = agreement.CreatedUtc;
        var parentId = agreement.ParentAgreementId;
        var seen = new HashSet<string>(StringComparer.Ordinal) { agreement.ItemId ?? string.Empty };

        while (!string.IsNullOrEmpty(parentId) && seen.Add(parentId) && await _store.FindByIdAsync(parentId) is { } earlier)
        {
            kept = earlier.CreatedUtc < kept ? earlier.CreatedUtc : kept;
            parentId = earlier.ParentAgreementId;
        }

        foreach (var state in _shapeStates)
        {
            if (await state.GetEntitlementsReportAsync() is { } report && report.CompletedUtc > kept)
            {
                kept = report.CompletedUtc;
            }
        }

        return AgreementPeriods.DayOf(agreement, kept);
    }

    private async Task<bool> IsVerifiedAsync()
    {
        foreach (var state in _shapeStates)
        {
            if (!await state.EntitlementsVerifiedAsync())
            {
                return false;
            }
        }

        return true;
    }
}
