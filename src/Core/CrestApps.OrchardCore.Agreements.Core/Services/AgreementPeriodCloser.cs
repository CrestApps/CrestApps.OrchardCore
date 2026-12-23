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

        // One suspended past its end is over too, though it stays suspended.
        var ended = agreement.Status is AgreementStatus.Expired or AgreementStatus.Canceled or AgreementStatus.Renewed
            || agreement.Status == AgreementStatus.Paused && lastDay < AgreementPeriods.DayOf(agreement, _clock.UtcNow);

        // One that ended before the site kept closed periods has nothing anyone waits for.
        if (ended && (lastDay is null || lastDay < await HistoryEndsAsync(agreement)))
        {
            agreement.PeriodsSettled = true;

            return [];
        }

        var closed = await CloseAsync(agreement, agreement, through, cancellationToken);

        agreement.PeriodsSettled = ended && lastDay <= through;

        if (agreement.PeriodsSettled)
        {
            agreement.LateWorkUntil = lastDay.Value.AddDays(AgreementsConstants.LateWorkDays);
        }

        return closed;
    }

    /// <summary>
    /// Records the usage logged for the closed periods of an agreement that ended, once its last one closed, when no
    /// renewal goes on to count it. What the last period had left covers it first. The caller saves the agreement.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The adjustments recorded.</returns>
    public async Task<IReadOnlyList<AgreementLateAdjustment>> AdjustLateAsync(Agreement agreement, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        if (!agreement.PeriodsSettled || agreement.LateWorkUntil is not { } until)
        {
            return [];
        }

        var today = AgreementPeriods.DayOf(agreement, _clock.UtcNow);

        if (today > until)
        {
            agreement.LateWorkUntil = null;

            return [];
        }

        var versions = await _store.ListVersionsAsync(agreement, cancellationToken: cancellationToken);
        var entitlements = AgreementBalanceService.EntitlementsOf(agreement);

        if (entitlements.All(versions.GoesOn))
        {
            return [];
        }

        agreement.LateAdjustments ??= [];
        List<Agreement> all = [agreement, .. versions.Earlier, .. versions.Later];
        var recorded = new List<AgreementLateAdjustment>();

        foreach (var (entitlement, result) in await AgreementBalanceService.CalculateAsync(agreement, versions, entitlements, today, _clock.UtcNow, _providers, _logger, closing: true, cancellationToken))
        {
            if (versions.GoesOn(entitlement))
            {
                continue;
            }

            foreach (var late in result.Late)
            {
                var last = agreement.ClosedPeriods.Where(period => AgreementBalanceService.IsOf(period, entitlement)).MaxBy(period => period.End);
                var left = last.Left - agreement.LateAdjustments.Where(adjustment => string.Equals(adjustment.CoveredByPeriodId, last.Id, StringComparison.Ordinal)).Sum(adjustment => adjustment.Covered);
                var covered = entitlement.Kind == EntitlementKind.Unlimited ? late.Amount : Math.Clamp(left, 0, late.Amount);
                var number = 1 + all.Sum(version => (version.LateAdjustments ?? []).Count(adjustment => string.Equals(adjustment.PeriodId, late.Period.Id, StringComparison.Ordinal)));
                var adjustment = new AgreementLateAdjustment
                {
                    Id = FormattableString.Invariant($"{late.Period.Id}:late:{number}"),
                    PeriodId = late.Period.Id,
                    PeriodStart = late.Period.Start,
                    PeriodEnd = late.Period.End,
                    EntitlementId = late.Period.EntitlementId,
                    EntitlementName = late.Period.EntitlementName,
                    Kind = late.Period.Kind,
                    Amount = late.Amount,
                    Covered = covered,
                    CoveredByPeriodId = covered > 0 ? last.Id : null,
                    Overage = late.Amount - covered,
                    OverageRate = late.Period.OverageRate,
                    Currency = late.Period.Currency,
                    Counted = late.Counted,
                    RecordedUtc = _clock.UtcNow,
                };

                CountLater(agreement, late.Period.Id, late.Amount);
                agreement.LateAdjustments.Add(adjustment);
                recorded.Add(adjustment);
            }
        }

        return recorded;
    }

    private static void CountLater(Agreement agreement, string periodId, decimal amount)
        => agreement.ClosedPeriods.Find(period => string.Equals(period.Id, periodId, StringComparison.Ordinal))?.CountedLater += amount;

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

        return await CloseAsync(agreement, terms, entitlements, through, _ => true, null, cancellationToken);
    }

    /// <summary>
    /// Closes every period up to a day, the running one too, with what was used of it so far. For a copy that shows what an
    /// agreement comes to until then.
    /// </summary>
    /// <param name="agreement">The copy.</param>
    /// <param name="day">The day.</param>
    /// <param name="amendment">An amendment that isn't saved yet, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    internal async Task CloseUntilAsync(Agreement agreement, DateOnly day, AgreementAmendment amendment, CancellationToken cancellationToken = default)
    {
        agreement.ClosedPeriods ??= [];

        var until = JsonSerializer.Deserialize<Agreement>(JsonSerializer.Serialize(agreement));
        until.ClosedPeriods = agreement.ClosedPeriods;
        until.EndDate = agreement.EndDate < day ? agreement.EndDate : day;

        var entitlements = AgreementBalanceService.EntitlementsOf(until);

        if (until.EndDate >= until.StartDate && entitlements.Any(entitlement => HasDue(until, entitlement, day)) && await IsVerifiedAsync())
        {
            await CloseAsync(agreement, until, entitlements, day, _ => true, amendment, cancellationToken);
        }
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
                closed.AddRange(await CloseAsync(agreement, until, entitlements, group.Key, indexes.Contains, null, cancellationToken));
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

        var others = after.Where(candidate => EntitlementCalculator.UnitOf(candidate.Kind) == EntitlementCalculator.UnitOf(entitlement.Kind)).ToList();
        var added = others.Where(candidate => !before.Any(earlier => IsSame(earlier, candidate))).ToList();

        if (added.Count > 0)
        {
            var last = added.Min(candidate => candidate.From ?? agreementStart).AddDays(-1);

            return last < today ? last : today;
        }

        // Another that was there already takes today's usage.
        return others.Count > 0 ? today.AddDays(-1) : today;
    }

    private async Task<IReadOnlyList<AgreementClosedPeriod>> CloseAsync(Agreement agreement, Agreement terms, IReadOnlyList<AgreementEntitlement> entitlements, DateOnly through, Func<int, bool> closes, AgreementAmendment unsaved, CancellationToken cancellationToken)
    {
        var closed = new List<AgreementClosedPeriod>();
        var history = await HistoryEndsAsync(agreement);
        var results = await AgreementBalanceService.CalculateAsync(terms, await _store.ListVersionsAsync(agreement, cancellationToken: cancellationToken), entitlements, through, _clock.UtcNow, _providers, _logger, closing: true, cancellationToken);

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
                    CountLater(agreement, late.PeriodId, late.Amount);
                }

                closed.Add(period);
            }
        }

        // A change of the rate during a period goes for the ones after it.
        if (closed.Exists(period => period.Kind == EntitlementKind.Hours))
        {
            List<AgreementAmendment> amendments = [.. await _store.ListAmendmentsAsync(agreement.ItemId, cancellationToken)];

            if (unsaved is not null)
            {
                amendments.Add(unsaved);
            }

            foreach (var period in closed.Where(period => period.Kind == EntitlementKind.Hours))
            {
                period.OverageRate = AgreementOverageRates.RateOn(amendments, period.EntitlementId, period.Start, period.OverageRate);
            }
        }

        agreement.ClosedPeriods.AddRange(closed);
        DropEntries(agreement, closed, results.Select(item => item.Result.Ledger).FirstOrDefault(ledger => ledger is not null));

        return [.. closed.OrderBy(period => period.Start).ThenBy(period => period.Order)];
    }

    // A period that ended so long ago that no late work is looked for in it keeps its totals, and of its entries only the
    // ones that are now in a later period, which must know what was counted of them. Its renewal looks no further back.
    private static void DropEntries(Agreement agreement, List<AgreementClosedPeriod> closed, CountedUsageLedger ledger)
    {
        if (ledger is null)
        {
            return;
        }

        var zone = AgreementPeriods.ZoneOf(agreement.TimeZoneId);

        foreach (var last in closed.GroupBy(period => (period.Kind, period.EntitlementId)).Select(group => group.MaxBy(period => period.End)))
        {
            var old = agreement.ClosedPeriods
                .Where(period => period.Kind == last.Kind && string.Equals(period.EntitlementId, last.EntitlementId, StringComparison.Ordinal) && period.End < last.End.AddDays(-AgreementBalanceService.LateUsageDays))
                .ToList();

            foreach (var period in old.Where(period => period.Counted is { Count: > 0 }))
            {
                var kept = period.Counted
                    .Where(entry => ledger.StartsOf(period.Kind, entry).Any(start => !old.Exists(other => AgreementPeriods.Holds(other, zone, start))))
                    .ToList();

                period.Counted = kept.Count > 0 ? kept : null;
            }
        }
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
        var kept = (await _store.ListVersionsAsync(agreement, all: true)).Earlier.Select(version => version.CreatedUtc).Append(agreement.CreatedUtc).Min();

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
