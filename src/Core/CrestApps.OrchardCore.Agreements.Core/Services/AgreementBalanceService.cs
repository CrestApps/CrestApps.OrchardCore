using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// Adds up the usage every provider reports under an agreement. An agreement with entitlements is computed per
/// entitlement (<see cref="EntitlementCalculator"/>); one without reads its earlier hours (<see cref="AgreementHours"/>)
/// as before: the time in the period, each entry rounded as the agreement says, against the hours the period covers.
/// </summary>
public sealed class AgreementBalanceService : IAgreementBalanceService
{
    // How far back usage logged after its period closed is looked for, in days before the first open one. What is logged
    // later than that counts nowhere.
    internal const int LateUsageDays = AgreementsConstants.LateUsageDays;

    private readonly ISession _session;
    private readonly AgreementStore _store;
    private readonly IEnumerable<IAgreementUsageProvider> _providers;
    private readonly IClock _clock;
    private readonly ILogger _logger;
    private readonly IAgreementShapeState _shapeState;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementBalanceService"/> class.
    /// </summary>
    public AgreementBalanceService(ISession session, AgreementStore store, IEnumerable<IAgreementUsageProvider> providers, IClock clock, ILogger<AgreementBalanceService> logger)
        : this(session, store, providers, clock, logger, null)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementBalanceService"/> class.
    /// </summary>
    public AgreementBalanceService(ISession session, AgreementStore store, IEnumerable<IAgreementUsageProvider> providers, IClock clock, ILogger<AgreementBalanceService> logger, IAgreementShapeState shapeState)
    {
        _session = session;
        _store = store;
        _providers = providers;
        _clock = clock;
        _logger = logger;
        _shapeState = shapeState;
    }

    /// <inheritdoc/>
    public async Task<AgreementBalance> GetBalanceAsync(Agreement agreement, DateOnly? date = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        var now = _clock.UtcNow;
        var day = date ?? AgreementPeriods.DayOf(agreement, now);

        if (await UsesEntitlementsAsync(agreement))
        {
            return ToHoursBalance(await ComputeEntitlementsAsync(agreement, await _store.ListVersionsAsync(agreement, cancellationToken: cancellationToken), null, day, now, _providers, _logger, cancellationToken));
        }

        return await ComputeHoursAsync(agreement, day, now, _providers, _logger, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<EntitlementBalance>> GetEntitlementBalancesAsync(Agreement agreement, DateOnly? date = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        var now = _clock.UtcNow;
        var day = date ?? AgreementPeriods.DayOf(agreement, now);

        var entitlements = await UsesEntitlementsAsync(agreement) || agreement.Entitlements is not { Count: > 0 }
            ? EntitlementsOf(agreement)
            : AgreementEntitlementMapping.FromHours(agreement.Hours) is { } fromHours ? [fromHours] : [];

        return await ComputeEntitlementsAsync(agreement, await _store.ListVersionsAsync(agreement, cancellationToken: cancellationToken), entitlements, day, now, _providers, _logger, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Agreement>> ListInForceAsync(string accountId, DateOnly? date = null, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(accountId))
        {
            return [];
        }

        var active = nameof(AgreementStatus.Active);
        var ids = (await _session.QueryIndex<AgreementIndex>(index => index.AccountId == accountId && index.Status == active, collection: AgreementsConstants.CollectionName).ListAsync(cancellationToken))
            .Select(index => index.ItemId)
            .ToList();
        var now = _clock.UtcNow;
        var agreements = new List<Agreement>();

        foreach (var id in ids)
        {
            if (await _store.FindByIdAsync(id, cancellationToken) is { } agreement && agreement.IsInForceOn(date ?? AgreementPeriods.DayOf(agreement, now)))
            {
                agreements.Add(agreement);
            }
        }

        return [.. agreements.OrderBy(agreement => agreement.StartDate).ThenBy(agreement => agreement.Number, StringComparer.Ordinal)];
    }

    /// <summary>
    /// Gives the entitlements an agreement is read as: its own, or its earlier hours as one Hours entitlement.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <returns>The entitlements.</returns>
    public static IReadOnlyList<AgreementEntitlement> EntitlementsOf(Agreement agreement)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        if (agreement.Entitlements is { Count: > 0 } entitlements)
        {
            return entitlements;
        }

        return AgreementEntitlementMapping.FromHours(agreement.Hours) is { } entitlement ? [entitlement] : [];
    }

    /// <summary>
    /// Computes an agreement's earlier hours as they always were: the period that holds a day (the whole agreement for
    /// a block, the calendar month for an allowance), every provider's time in it rounded up per entry, the pieces
    /// of a split one together.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="date">A day of the period.</param>
    /// <param name="now">The time it is, in UTC: an open block counts the time started before a minute past it.</param>
    /// <param name="providers">The usage providers.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The balance, or <see langword="null"/> when the agreement covers no hours.</returns>
    public static async Task<AgreementBalance> ComputeHoursAsync(Agreement agreement, DateOnly date, DateTime now, IEnumerable<IAgreementUsageProvider> providers, ILogger logger, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        var hours = agreement.Hours;

        // One canceled before it started covers nothing.
        if (hours is null || hours.Kind == AgreementHoursKind.None || AgreementPeriods.LastDayOf(agreement) < agreement.StartDate)
        {
            return null;
        }

        var (start, end) = AgreementPeriods.PeriodOf(agreement, date);
        var fromUtc = AgreementPeriods.StartOfDayUtc(agreement, start);

        // A block with no end runs until now: nothing is spent in the future.
        var toUtc = end is { } last ? AgreementPeriods.StartOfDayUtc(agreement, last.AddDays(1)) : now.AddMinutes(1);
        var entries = new List<(AgreementUsage, double)>();

        var pieces = new PieceRounding();

        foreach (var entry in (await ListUsageAsync(agreement, fromUtc, toUtc, now, providers, logger, strict: false, cancellationToken)).OrderBy(entry => entry.StartUtc))
        {
            if (entry.Unit == AgreementUsageUnit.Minutes && entry.Minutes > 0)
            {
                entries.Add((entry, (double)pieces.Count(entry, hours.RoundingMinutes)));
            }
        }

        return new AgreementBalance
        {
            PeriodStart = start,
            PeriodEnd = end,
            CoveredMinutes = (double)(hours.Hours * 60),
            UsedMinutes = entries.Sum(entry => entry.Item2),
            Entries = [.. entries],
        };
    }

    /// <summary>
    /// Computes an agreement's entitlements as they stand on a day, by themselves: usage logged late for an earlier version
    /// of the agreement is left out.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="date">The day.</param>
    /// <param name="now">The time it is, in UTC: an open block counts the time started before a minute past it.</param>
    /// <param name="providers">The usage providers.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The balance of each entitlement.</returns>
    public static Task<IReadOnlyList<EntitlementBalance>> ComputeEntitlementsAsync(Agreement agreement, DateOnly date, DateTime now, IEnumerable<IAgreementUsageProvider> providers, ILogger logger, CancellationToken cancellationToken = default)
        => ComputeEntitlementsAsync(agreement, AgreementVersions.None, null, date, now, providers, logger, cancellationToken);

    /// <summary>
    /// Reads the balance of an agreement's first Hours entitlement as the earlier hours balance, so the pages, warnings
    /// and tools that read hours keep working.
    /// </summary>
    /// <param name="balances">The entitlements' balances.</param>
    /// <returns>The hours balance, or <see langword="null"/> when no Hours entitlement has a period on the day.</returns>
    public static AgreementBalance ToHoursBalance(IReadOnlyList<EntitlementBalance> balances)
    {
        if (balances?.FirstOrDefault(balance => balance.Entitlement.Kind == EntitlementKind.Hours) is not { Current: { } current })
        {
            return null;
        }

        return new AgreementBalance
        {
            PeriodStart = current.Start,
            PeriodEnd = current.End,
            CoveredMinutes = (double)current.Available,
            UsedMinutes = (double)current.Used,
            Entries = [.. current.Entries.Select(entry => (entry.Usage, (double)entry.Counted))],
        };
    }

    private async Task<bool> UsesEntitlementsAsync(Agreement agreement)
    {
        // Hours alone are read as they always were, until one of their periods closed: the closed one says how it stood.
        if (agreement.Entitlements is not { Count: > 0 })
        {
            return agreement.ClosedPeriods is { Count: > 0 };
        }

        // An agreement whose entitlements are only the copy of its earlier hours the entitlements step wrote reads the
        // hours until the step has verified the balances are the same (decision D-19). Entitlements changed since, in
        // the editor that shows only them, are the agreement's terms and are read at once.
        return agreement.Hours is null
            || agreement.Hours.Kind == AgreementHoursKind.None
            || !AgreementEntitlementMapping.IsHoursCopy(agreement)
            || _shapeState is null
            || await _shapeState.EntitlementsVerifiedAsync();
    }

    private static async Task<IReadOnlyList<EntitlementBalance>> ComputeEntitlementsAsync(Agreement agreement, AgreementVersions versions, IReadOnlyList<AgreementEntitlement> entitlements, DateOnly date, DateTime now, IEnumerable<IAgreementUsageProvider> providers, ILogger logger, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        var balances = new List<EntitlementBalance>();

        foreach (var (entitlement, result) in await CalculateAsync(agreement, versions, entitlements ?? EntitlementsOf(agreement), date, now, providers, logger, closing: false, cancellationToken))
        {
            if (result.Error is not null)
            {
                logger.LogWarning("The entitlement {EntitlementId} of the agreement {AgreementId} can't be computed: {Error}.", entitlement.Id, agreement.ItemId, result.Error);
            }

            balances.Add(new EntitlementBalance
            {
                Entitlement = entitlement,
                Periods = result.Periods,
                Current = result.Periods.LastOrDefault(period => period.Start <= date),
                Purchases = result.Purchases,
                LateUsage = versions.GoesOn(entitlement) ? 0 : result.LateUsage,
            });
        }

        return balances;
    }

    /// <summary>
    /// Computes each entitlement of an agreement through the period that holds a day.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="versions">Its other versions.</param>
    /// <param name="entitlements">The entitlements.</param>
    /// <param name="date">The day.</param>
    /// <param name="now">The time it is, in UTC.</param>
    /// <param name="providers">The usage providers.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="closing">Whether periods are closed with the result: every period since the last closed one is
    /// computed, and a provider that fails fails the computation instead of being logged and left out, since a period
    /// must not close without part of its usage.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Each entitlement with its result, which has no periods when the entitlement hasn't started.</returns>
    internal static async Task<IReadOnlyList<(AgreementEntitlement Entitlement, EntitlementResult Result)>> CalculateAsync(Agreement agreement, AgreementVersions versions, IReadOnlyList<AgreementEntitlement> entitlements, DateOnly date, DateTime now, IEnumerable<IAgreementUsageProvider> providers, ILogger logger, bool closing, CancellationToken cancellationToken)
    {
        var zone = AgreementPeriods.ZoneOf(agreement.TimeZoneId);
        var lastDay = AgreementPeriods.LastDayOf(agreement);

        // Only carried amounts, purchases and closing need earlier periods; otherwise the period that holds the day is
        // enough.
        var fromStart = closing || entitlements.Any(entitlement => entitlement.Period != EntitlementPeriod.Term
            && ((entitlement.Rollover?.Mode ?? RolloverMode.None) != RolloverMode.None || entitlement.Purchases is { Count: > 0 }));
        var plans = new List<Plan>();

        // A version before this one counts its own late usage until its last period closed.
        var settled = versions.Earlier.TakeWhile(version => version.PeriodsSettled).ToList();

        foreach (var entitlement in entitlements)
        {
            var closed = (agreement.ClosedPeriods ?? []).Where(period => IsOf(period, entitlement)).OrderBy(period => period.Start).ToList();
            var first = entitlement.From is { } from && from > agreement.StartDate ? from : agreement.StartDate;
            var openStart = closed.Count > 0 && closed[^1].End.AddDays(1) is var next && next > first ? next : first;

            if (date < (closed.Count > 0 && closed[0].Start < first ? closed[0].Start : first))
            {
                continue;
            }

            // It ended before it gave anything, as a renewal canceled before it started.
            if (closed.Count == 0 && lastDay < openStart)
            {
                continue;
            }

            // Late work of the versions before it counts in the first open period.
            var earlier = settled
                .SelectMany(version => version.ClosedPeriods ?? [])
                .Where(period => IsOf(period, entitlement) && period.End >= openStart.AddDays(-LateUsageDays))
                .ToList();
            var usageFrom = closed.Find(period => period.End >= openStart.AddDays(-LateUsageDays))?.Start ?? openStart;

            // A day in a period that closed long ago reads that period's entries too, to show them.
            var readFrom = closed.LastOrDefault(period => period.Start <= date) is { } holding && holding.Start < usageFrom ? holding.Start : usageFrom;

            if (entitlement.Period == EntitlementPeriod.Term)
            {
                plans.Add(PlanOf(lastDay is { } end ? AgreementPeriods.StartOfDayUtc(agreement, end.AddDays(1)) : now.AddMinutes(1)));

                continue;
            }

            // After the agreement's end, its last period is the one to read.
            var (periodStart, periodEnd) = EntitlementCalculator.CalendarPeriodOf(entitlement.Period, lastDay < date ? lastDay.Value : date);

            if (!fromStart && closed.Count == 0 && earlier.Count == 0 && periodStart > openStart)
            {
                openStart = periodStart;
                usageFrom = periodStart;
                readFrom = periodStart;
            }

            var last = lastDay is { } agreementEnd && agreementEnd < periodEnd ? agreementEnd : periodEnd;

            plans.Add(PlanOf(AgreementPeriods.StartOfDayUtc(agreement, last.AddDays(1))));

            // The usage read is that of the days, and of the closed periods as they were, whatever the agreement's time zone
            // became since.
            Plan PlanOf(DateTime toUtc)
            {
                var read = closed.Where(period => period.Start >= readFrom && period.Start <= date).ToList();

                return new Plan(
                    entitlement,
                    closed,
                    earlier,
                    openStart,
                    usageFrom,
                    read.Select(period => AgreementPeriods.StartOf(period, zone)).Append(AgreementPeriods.StartOfDayUtc(agreement, readFrom)).Min(),
                    read.Select(period => AgreementPeriods.EndOf(period, zone)).Append(toUtc).Max());
            }
        }

        // Once its last period closed, work charged to a renewal for a day of this version is late work of this one.
        var over = plans.Count > 0 && plans.TrueForAll(plan => plan.Closed.Count > 0 && lastDay <= plan.Closed[^1].End);
        List<Agreement> all = [agreement, .. versions.Earlier, .. versions.Later];
        var ledger = new CountedUsageLedger(all.SelectMany(version => version.ClosedPeriods ?? []), all.SelectMany(version => version.LateAdjustments ?? []), zone);
        var (usageFromUtc, usageToUtc) = plans.Count == 0 ? default : (plans.Min(plan => plan.FromUtc), plans.Max(plan => plan.ToUtc));
        var usage = plans.Count == 0
            ? []
            : await ListUsageAsync(
                [agreement, .. over ? versions.Later : []],
                usageFromUtc,
                usageToUtc,
                now,
                providers,
                logger,
                strict: closing,
                cancellationToken);
        ledger.Read(usage, usageFromUtc, usageToUtc);
        var drawn = usage
            .Where(entry => !settled.Exists(version => (version.ClosedPeriods ?? []).Exists(period => AgreementPeriods.Holds(period, AgreementPeriods.ZoneOf(version.TimeZoneId), entry.StartUtc))))
            .Select(entry => (Usage: entry, By: DrawnBy(agreement, entitlements, entry)))
            .ToList();
        var earlierDrawn = new List<(AgreementUsage Usage, AgreementEntitlement By)>();

        foreach (var version in settled)
        {
            var read = (version.ClosedPeriods ?? []).Where(period => plans.Exists(plan => plan.Earlier.Contains(period))).ToList();

            if (read.Count == 0)
            {
                continue;
            }

            var versionZone = AgreementPeriods.ZoneOf(version.TimeZoneId);
            var its = EntitlementsOf(version);

            // Work for a day of the version is charged to it, or to the renewal when its ticket moved on.
            var fromUtc = read.Min(period => AgreementPeriods.StartOf(period, versionZone));
            var toUtc = read.Max(period => AgreementPeriods.EndOf(period, versionZone));
            var earlierUsage = await ListUsageAsync([version, agreement], fromUtc, toUtc, now, providers, logger, strict: closing, cancellationToken);
            ledger.Read(earlierUsage, fromUtc, toUtc);
            earlierDrawn.AddRange(earlierUsage.Select(entry => (entry, DrawnBy(version, its, entry))));
        }

        var adjustments = all.SelectMany(version => version.LateAdjustments ?? []).ToList();
        var results = new List<(AgreementEntitlement, EntitlementResult)>();

        foreach (var entitlement in entitlements)
        {
            if (plans.Find(candidate => ReferenceEquals(candidate.Entitlement, entitlement)) is not { } plan)
            {
                results.Add((entitlement, new EntitlementResult()));

                continue;
            }

            results.Add((entitlement, EntitlementCalculator.Calculate(new EntitlementCalculation
            {
                AgreementId = agreement.ItemId,
                Currency = agreement.Currency,
                Entitlement = entitlement,
                RoundingMinutes = agreement.Hours?.RoundingMinutes ?? 0,
                Start = plan.Start,
                End = lastDay,
                Through = entitlement.Period == EntitlementPeriod.Term ? null : date,
                TimeZoneId = agreement.TimeZoneId,
                Closed = plan.Closed,
                Earlier = plan.Earlier,
                EarlierUsage = [.. earlierDrawn.Where(entry => entry.By is { } by && by.Kind == entitlement.Kind && string.Equals(by.Id, entitlement.Id, StringComparison.Ordinal)).Select(entry => entry.Usage)],
                Ledger = ledger,
                LateAdjustments = adjustments,
                UsageFrom = plan.UsageFrom,
                Usage = [.. drawn
                    .Where(entry => ReferenceEquals(entry.By, entitlement) && entry.Usage.StartUtc >= plan.FromUtc && entry.Usage.StartUtc < plan.ToUtc)
                    .Select(entry => new EntitlementUsage(entry.Usage))],
            })));
        }

        return results;
    }

    /// <summary>
    /// Tells whether a closed period is one of an entitlement's.
    /// </summary>
    /// <param name="period">The closed period.</param>
    /// <param name="entitlement">The entitlement.</param>
    /// <returns>Whether it is.</returns>
    internal static bool IsOf(AgreementClosedPeriod period, AgreementEntitlement entitlement)
        => period.Kind == entitlement.Kind && string.Equals(period.EntitlementId, entitlement.Id, StringComparison.Ordinal);

    // An entry draws the entitlement it names, else the first entitlement of its unit that counted on its day: for time,
    // an unlimited one first (it consumes nothing), then hours. In a closed period the entitlements stand as they did when
    // it closed, so changing them since moves none of its usage: usage of one that was removed is nobody's.
    private static AgreementEntitlement DrawnBy(Agreement agreement, IReadOnlyList<AgreementEntitlement> entitlements, AgreementUsage usage)
    {
        var zone = AgreementPeriods.ZoneOf(agreement.TimeZoneId);
        var day = AgreementPeriods.CountingDayOf(agreement.ClosedPeriods ?? [], zone, usage.StartUtc);
        var closed = (agreement.ClosedPeriods ?? []).Where(period => AgreementPeriods.Holds(period, zone, usage.StartUtc)).ToList();
        var candidates = new List<(EntitlementKind Kind, string Id, int Order, AgreementEntitlement Entitlement)>();

        for (var i = 0; i < entitlements.Count; i++)
        {
            var entitlement = entitlements[i];

            if (closed.Find(period => IsOf(period, entitlement)) is { } period)
            {
                closed.Remove(period);
                candidates.Add((entitlement.Kind, entitlement.Id, period.Order, entitlement));
            }
            else if (entitlement.From is null || entitlement.From <= day)
            {
                candidates.Add((entitlement.Kind, entitlement.Id, i, entitlement));
            }
        }

        // A removed one comes before another that took its place in the order since.
        candidates.InsertRange(0, closed.Select(period => (period.Kind, period.EntitlementId, period.Order, (AgreementEntitlement)null)));

        if (!string.IsNullOrEmpty(usage.EntitlementId) && candidates.Exists(candidate => string.Equals(candidate.Id, usage.EntitlementId, StringComparison.Ordinal)))
        {
            return candidates.Find(candidate => string.Equals(candidate.Id, usage.EntitlementId, StringComparison.Ordinal)).Entitlement;
        }

        EntitlementKind[] kinds = usage.Unit switch
        {
            AgreementUsageUnit.Money => [EntitlementKind.Money],
            AgreementUsageUnit.Incidents => [EntitlementKind.Incidents],
            _ => [EntitlementKind.Unlimited, EntitlementKind.Hours],
        };

        return kinds
            .Select(kind => candidates.Where(candidate => candidate.Kind == kind).OrderBy(candidate => candidate.Order).ToList())
            .FirstOrDefault(found => found.Count > 0)?[0].Entitlement;
    }

    // The usage charged to any of the versions of an agreement. The provider of one may give that of another too.
    private static async Task<List<AgreementUsage>> ListUsageAsync(IReadOnlyList<Agreement> versions, DateTime fromUtc, DateTime toUtc, DateTime nowUtc, IEnumerable<IAgreementUsageProvider> providers, ILogger logger, bool strict, CancellationToken cancellationToken)
    {
        var entries = new List<AgreementUsage>();
        var known = new HashSet<(string, DateTime)>();

        foreach (var version in versions)
        {
            var added = (await ListUsageAsync(version, fromUtc, toUtc, nowUtc, providers, logger, strict, cancellationToken))
                .Select(entry => (Key: (EntitlementCalculator.KeyOf(entry.Unit, entry.Source, entry.EntryId, entry.SourceRef, entry.StartUtc), entry.StartUtc), Usage: entry))
                .Where(entry => !known.Contains(entry.Key))
                .ToList();

            entries.AddRange(added.Select(entry => entry.Usage));
            known.UnionWith(added.Select(entry => entry.Key));
        }

        return entries;
    }

    private static async Task<List<AgreementUsage>> ListUsageAsync(Agreement agreement, DateTime fromUtc, DateTime toUtc, DateTime nowUtc, IEnumerable<IAgreementUsageProvider> providers, ILogger logger, bool strict, CancellationToken cancellationToken)
    {
        var entries = new List<AgreementUsage>();

        foreach (var provider in providers ?? [])
        {
            IReadOnlyList<AgreementUsage> usage;

            try
            {
                usage = provider is ITimedAgreementUsageProvider timed
                    ? await timed.ListAsync(agreement, fromUtc, toUtc, nowUtc, cancellationToken)
                    : await provider.ListAsync(agreement, fromUtc, toUtc, cancellationToken);
            }
            catch (Exception exception) when (!strict && exception is not OperationCanceledException)
            {
                logger.LogError(exception, "The agreement usage provider {Provider} failed on agreement {AgreementId}.", provider.Name, agreement.ItemId);

                continue;
            }

            foreach (var entry in usage ?? [])
            {
                if (entry.StartUtc >= fromUtc && entry.StartUtc < toUtc)
                {
                    entry.Source ??= provider.Name;
                    entries.Add(entry);
                }
            }
        }

        return entries;
    }

    private sealed record Plan(AgreementEntitlement Entitlement, IReadOnlyList<AgreementClosedPeriod> Closed, IReadOnlyList<AgreementClosedPeriod> Earlier, DateOnly Start, DateOnly UsageFrom, DateTime FromUtc, DateTime ToUtc);
}
