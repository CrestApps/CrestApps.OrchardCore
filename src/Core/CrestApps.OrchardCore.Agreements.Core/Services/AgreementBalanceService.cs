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
            return ToHoursBalance(await ComputeEntitlementsAsync(agreement, day, now, _providers, _logger, cancellationToken));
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

        return await ComputeEntitlementsAsync(agreement, entitlements, day, now, _providers, _logger, cancellationToken);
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
    /// a block, the calendar month for an allowance), every provider's time in it rounded up per entry.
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

        if (hours is null || hours.Kind == AgreementHoursKind.None)
        {
            return null;
        }

        var (start, end) = AgreementPeriods.PeriodOf(agreement, date);
        var fromUtc = AgreementPeriods.StartOfDayUtc(agreement, start);

        // A block with no end runs until now: nothing is spent in the future.
        var toUtc = end is { } last ? AgreementPeriods.StartOfDayUtc(agreement, last.AddDays(1)) : now.AddMinutes(1);
        var entries = new List<(AgreementUsage, double)>();

        foreach (var entry in await ListUsageAsync(agreement, fromUtc, toUtc, providers, logger, cancellationToken))
        {
            if (entry.Unit == AgreementUsageUnit.Minutes && entry.Minutes > 0)
            {
                entries.Add((entry, AgreementPeriods.Round(entry.Minutes, hours.RoundingMinutes)));
            }
        }

        return new AgreementBalance
        {
            PeriodStart = start,
            PeriodEnd = end,
            CoveredMinutes = (double)(hours.Hours * 60),
            UsedMinutes = entries.Sum(entry => entry.Item2),
            Entries = [.. entries.OrderBy(entry => entry.Item1.StartUtc)],
        };
    }

    /// <summary>
    /// Computes an agreement's entitlements as they stand on a day.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="date">The day.</param>
    /// <param name="now">The time it is, in UTC: an open block counts the time started before a minute past it.</param>
    /// <param name="providers">The usage providers.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The balance of each entitlement.</returns>
    public static Task<IReadOnlyList<EntitlementBalance>> ComputeEntitlementsAsync(Agreement agreement, DateOnly date, DateTime now, IEnumerable<IAgreementUsageProvider> providers, ILogger logger, CancellationToken cancellationToken = default)
        => ComputeEntitlementsAsync(agreement, null, date, now, providers, logger, cancellationToken);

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
        if (agreement.Entitlements is not { Count: > 0 })
        {
            return false;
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

    private static async Task<IReadOnlyList<EntitlementBalance>> ComputeEntitlementsAsync(Agreement agreement, IReadOnlyList<AgreementEntitlement> entitlements, DateOnly date, DateTime now, IEnumerable<IAgreementUsageProvider> providers, ILogger logger, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        entitlements ??= EntitlementsOf(agreement);

        if (entitlements.Count == 0 || date < agreement.StartDate)
        {
            return [.. entitlements.Select(entitlement => new EntitlementBalance { Entitlement = entitlement })];
        }

        var zone = agreement.TimeZoneId;
        var rounding = agreement.Hours?.RoundingMinutes ?? 0;

        // Only carried amounts and purchases need earlier periods; otherwise the period that holds the day is enough.
        var fromStart = entitlements.Any(entitlement => entitlement.Period != EntitlementPeriod.Term
            && ((entitlement.Rollover?.Mode ?? RolloverMode.None) != RolloverMode.None || entitlement.Purchases is { Count: > 0 }));
        var plans = entitlements.Select(entitlement =>
        {
            if (entitlement.Period == EntitlementPeriod.Term)
            {
                return (entitlement, Start: agreement.StartDate, ToUtc: agreement.EndDate is { } end ? AgreementPeriods.StartOfDayUtc(agreement, end.AddDays(1)) : now.AddMinutes(1));
            }

            var (periodStart, periodEnd) = EntitlementCalculator.CalendarPeriodOf(entitlement.Period, date);
            var start = fromStart || periodStart < agreement.StartDate ? agreement.StartDate : periodStart;
            var last = agreement.EndDate is { } agreementEnd && agreementEnd < periodEnd ? agreementEnd : periodEnd;

            return (entitlement, Start: start, ToUtc: AgreementPeriods.StartOfDayUtc(agreement, last.AddDays(1)));
        }).ToList();

        var usage = await ListUsageAsync(
            agreement,
            AgreementPeriods.StartOfDayUtc(agreement, plans.Min(plan => plan.Start)),
            plans.Max(plan => plan.ToUtc),
            providers,
            logger,
            cancellationToken);

        var balances = new List<EntitlementBalance>();

        foreach (var (entitlement, start, toUtc) in plans)
        {
            var fromUtc = AgreementPeriods.StartOfDayUtc(agreement, start);
            var result = EntitlementCalculator.Calculate(new EntitlementCalculation
            {
                Entitlement = entitlement,
                RoundingMinutes = rounding,
                Start = start,
                End = agreement.EndDate,
                Through = entitlement.Period == EntitlementPeriod.Term ? null : date,
                TimeZoneId = zone,
                Usage = [.. usage
                    .Where(entry => entry.StartUtc >= fromUtc && entry.StartUtc < toUtc && Draws(entitlements, entitlement, entry))
                    .Select(entry => new EntitlementUsage(entry))],
            });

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
            });
        }

        return balances;
    }

    // An entry draws the entitlement it names, else the first entitlement of its unit: for time, an unlimited one first
    // (it consumes nothing), then hours.
    private static bool Draws(IReadOnlyList<AgreementEntitlement> entitlements, AgreementEntitlement entitlement, AgreementUsage usage)
    {
        if (!string.IsNullOrEmpty(usage.EntitlementId) && entitlements.Any(candidate => string.Equals(candidate.Id, usage.EntitlementId, StringComparison.Ordinal)))
        {
            return string.Equals(entitlement.Id, usage.EntitlementId, StringComparison.Ordinal);
        }

        var target = usage.Unit switch
        {
            AgreementUsageUnit.Money => entitlements.FirstOrDefault(candidate => candidate.Kind == EntitlementKind.Money),
            AgreementUsageUnit.Incidents => entitlements.FirstOrDefault(candidate => candidate.Kind == EntitlementKind.Incidents),
            _ => entitlements.FirstOrDefault(candidate => candidate.Kind == EntitlementKind.Unlimited) ?? entitlements.FirstOrDefault(candidate => candidate.Kind == EntitlementKind.Hours),
        };

        return ReferenceEquals(target, entitlement);
    }

    private static async Task<List<AgreementUsage>> ListUsageAsync(Agreement agreement, DateTime fromUtc, DateTime toUtc, IEnumerable<IAgreementUsageProvider> providers, ILogger logger, CancellationToken cancellationToken)
    {
        var entries = new List<AgreementUsage>();

        foreach (var provider in providers ?? [])
        {
            IReadOnlyList<AgreementUsage> usage;

            try
            {
                usage = await provider.ListAsync(agreement, fromUtc, toUtc, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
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
}
