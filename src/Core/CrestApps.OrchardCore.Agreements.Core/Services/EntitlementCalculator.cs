using CrestApps.OrchardCore.Agreements.Models;
using NodaTime;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// What <see cref="EntitlementCalculator"/> works on: one entitlement, the agreement's days and rounding, and the usage.
/// </summary>
public sealed class EntitlementCalculation
{
    /// <summary>
    /// Gets or sets the entitlement.
    /// </summary>
    public AgreementEntitlement Entitlement { get; set; }

    /// <summary>
    /// Gets or sets what each entry of time is rounded up to, in minutes: 0, 6, 15 or 30.
    /// </summary>
    public int RoundingMinutes { get; set; }

    /// <summary>
    /// Gets or sets the agreement's first day; empty starts with the earliest usage.
    /// </summary>
    public DateOnly? Start { get; set; }

    /// <summary>
    /// Gets or sets the agreement's last day; empty when it runs on.
    /// </summary>
    public DateOnly? End { get; set; }

    /// <summary>
    /// Gets or sets the last day to report; empty reports through the end, else through the latest usage.
    /// </summary>
    public DateOnly? Through { get; set; }

    /// <summary>
    /// Gets or sets the agreement's time zone id; empty is UTC.
    /// </summary>
    public string TimeZoneId { get; set; }

    /// <summary>
    /// Gets or sets the usage, each with the local day it counts on when it has no start.
    /// </summary>
    public IReadOnlyList<EntitlementUsage> Usage { get; set; } = [];

    /// <summary>
    /// Gets or sets the entitlement's periods that are closed. They are given back as they closed, and the open periods
    /// go on from the last one: its carried amounts, what it had used of the purchases, and the day after its end.
    /// </summary>
    public IReadOnlyList<AgreementClosedPeriod> Closed { get; set; } = [];

    /// <summary>
    /// Gets or sets the first day <see cref="Usage"/> holds everything from. Closed periods that start before it are not
    /// checked for usage logged after they closed.
    /// </summary>
    public DateOnly? UsageFrom { get; set; }

    /// <summary>
    /// Gets or sets the entitlement's closed periods in the earlier versions of the agreement, whose late usage counts in
    /// the first open period too. They are not given back.
    /// </summary>
    public IReadOnlyList<AgreementClosedPeriod> Earlier { get; set; } = [];

    /// <summary>
    /// Gets or sets the usage of the days of <see cref="Earlier"/>.
    /// </summary>
    public IReadOnlyList<AgreementUsage> EarlierUsage { get; set; } = [];

    /// <summary>
    /// Gets or sets every closed period that may have counted an entry of the usage: of each entitlement, in each version
    /// of the agreement. <see langword="null"/> is <see cref="Closed"/> and <see cref="Earlier"/>.
    /// </summary>
    public IReadOnlyList<AgreementClosedPeriod> CountedIn { get; set; }

    /// <summary>
    /// Gets or sets the late adjustments that may have.
    /// </summary>
    public IReadOnlyList<AgreementLateAdjustment> LateAdjustments { get; set; } = [];

    /// <summary>
    /// Gets or sets the agreement, for the ids of the periods to close.
    /// </summary>
    public string AgreementId { get; set; }

    /// <summary>
    /// Gets or sets the agreement's currency, kept on the periods to close.
    /// </summary>
    public string Currency { get; set; }
}

/// <summary>
/// An entry of usage given to <see cref="EntitlementCalculator"/>.
/// </summary>
/// <param name="Usage">The entry as its provider reported it; its start orders the entries.</param>
/// <param name="Date">The local day it counts on when it has no start; otherwise <see langword="null"/>.</param>
public sealed record EntitlementUsage(AgreementUsage Usage, DateOnly? Date = null);

/// <summary>
/// The result of <see cref="EntitlementCalculator.Calculate"/>: the periods, the purchases and the entries, or why the
/// entitlement can't be computed.
/// </summary>
public sealed class EntitlementResult
{
    /// <summary>
    /// Gets or sets the reason the entitlement is refused, such as <c>negative-amount</c>; <see langword="null"/> when
    /// it is computed.
    /// </summary>
    public string Error { get; set; }

    /// <summary>
    /// Gets or sets the periods, first to last.
    /// </summary>
    public IReadOnlyList<EntitlementPeriodBalance> Periods { get; set; } = [];

    /// <summary>
    /// Gets or sets the purchases, as of the last day of the last period.
    /// </summary>
    public IReadOnlyList<EntitlementPurchaseBalance> Purchases { get; set; } = [];

    /// <summary>
    /// Gets or sets the open periods that have a last day, each as it would be kept if it closed now.
    /// </summary>
    public IReadOnlyList<AgreementClosedPeriod> Closable { get; set; } = [];

    /// <summary>
    /// Gets or sets the usage logged for closed periods after they closed that no open period is left to count.
    /// </summary>
    public decimal LateUsage { get; set; }

    /// <summary>
    /// Gets or sets <see cref="LateUsage"/> by the period it is of.
    /// </summary>
    internal IReadOnlyList<EntitlementLateUsage> Late { get; set; } = [];
}

/// <summary>
/// Usage logged for a closed period after it closed.
/// </summary>
/// <param name="Period">The period.</param>
/// <param name="Amount">The amount, rounded as the period rounded it.</param>
/// <param name="Counted">The entries, or <see langword="null"/> when the period didn't keep its own.</param>
internal sealed record EntitlementLateUsage(AgreementClosedPeriod Period, decimal Amount, List<AgreementCountedUsage> Counted);

/// <summary>
/// Computes an entitlement's balance from usage (plan M09 C; decision D-06): calendar periods in the agreement's time
/// zone, each entry rounded and drawn in start order from carried amounts (oldest first), then the period's allowance,
/// then purchases valid on its day (earliest end first), then overage; unused allowance carried, capped and expired as
/// the rollover says. A closed period is given back as it closed; what was logged for it since is drawn first in the first
/// open period. An entry a closed period counted counts again only by what it gained since, wherever it was moved. Pure:
/// the same usage always gives the same balance.
/// </summary>
public static class EntitlementCalculator
{
    /// <summary>
    /// The roundings an agreement can have, in minutes.
    /// </summary>
    public static readonly IReadOnlyList<int> Roundings = AgreementsConstants.RoundingMinutes;

    /// <summary>
    /// Checks an entitlement's settings.
    /// </summary>
    /// <param name="entitlement">The entitlement.</param>
    /// <param name="roundingMinutes">The agreement's rounding.</param>
    /// <returns>The reason it is refused (<c>negative-amount</c>, <c>invalid-rounding</c>, <c>cap-percent-required</c>,
    /// <c>invalid-cap-percent</c>, <c>invalid-expires-after-periods</c>, <c>invalid-purchase-range</c>), or
    /// <see langword="null"/>.</returns>
    public static string Validate(AgreementEntitlement entitlement, int roundingMinutes)
    {
        ArgumentNullException.ThrowIfNull(entitlement);

        if (entitlement.Amount < 0 || (entitlement.Purchases ?? []).Any(purchase => purchase.Amount < 0))
        {
            return "negative-amount";
        }

        if (!Roundings.Contains(roundingMinutes))
        {
            return "invalid-rounding";
        }

        if (RollsOver(entitlement) && entitlement.Rollover is { } rollover)
        {
            if (rollover.Mode == RolloverMode.CarryCapped && rollover.CapPercent is null)
            {
                return "cap-percent-required";
            }

            if (rollover.Mode == RolloverMode.CarryCapped && rollover.CapPercent is < 1 or > 100)
            {
                return "invalid-cap-percent";
            }

            if (rollover.Mode != RolloverMode.None && rollover.ExpiresAfterPeriods is < 1)
            {
                return "invalid-expires-after-periods";
            }
        }

        if ((entitlement.Purchases ?? []).Any(purchase => purchase.To < purchase.From))
        {
            return "invalid-purchase-range";
        }

        return null;
    }

    /// <summary>
    /// Computes an entitlement.
    /// </summary>
    /// <param name="calculation">What to compute.</param>
    /// <returns>The periods, purchases and entries, or the reason it is refused.</returns>
    public static EntitlementResult Calculate(EntitlementCalculation calculation)
    {
        ArgumentNullException.ThrowIfNull(calculation);

        var entitlement = calculation.Entitlement ?? throw new ArgumentException("The entitlement is required.", nameof(calculation));

        if (Validate(entitlement, calculation.RoundingMinutes) is { } error)
        {
            return new EntitlementResult { Error = error };
        }

        var zone = AgreementPeriods.ZoneOf(calculation.TimeZoneId);
        var unlimited = entitlement.Kind == EntitlementKind.Unlimited;
        var timed = entitlement.Kind is EntitlementKind.Hours or EntitlementKind.Unlimited;

        // Every entry with its local day and the moment it starts (a day alone starts at local midnight).
        var entries = (calculation.Usage ?? [])
            .Select((item, index) =>
            {
                var date = item.Date ?? DayOf(zone, item.Usage.StartUtc);
                var start = item.Date is null ? item.Usage.StartUtc : StartOfDayUtc(zone, date);

                return (item.Usage, Date: date, Start: start, Index: index, Raw: item.Usage.Amount);
            })
            .ToList();

        if (entries.Count == 0 && calculation.Start is null)
        {
            return new EntitlementResult { Purchases = SummarizePurchases(entitlement, [], calculation.Through ?? DateOnly.MinValue) };
        }

        var closed = (calculation.Closed ?? []).OrderBy(period => period.Start).ToList();
        var earlier = (calculation.Earlier ?? []).OrderBy(period => period.Start).ToList();
        var adjustments = calculation.LateAdjustments ?? [];
        var before = new CountedBefore(calculation.CountedIn ?? [.. earlier, .. closed], adjustments, entitlement.Kind);
        var rows = new List<EntitlementPeriodBalance>(closed.Count);
        var late = new List<EntitlementLateUsage>();

        decimal CountedOf(decimal raw, int roundingMinutes) => timed ? Round(raw, roundingMinutes) : raw;

        // What the period counted, and what a later one already counts for it, isn't late. Usage removed since changes
        // nothing: the period is closed.
        void AddLate(AgreementClosedPeriod period, IEnumerable<AgreementUsage> own)
        {
            var since = own
                .Select(usage => Counted(usage, before.Take(usage, CountedOf(usage.Amount, period.RoundingMinutes))))
                .Where(item => item.Amount > 0)
                .ToList();
            var amount = since.Sum(item => item.Amount);

            if (period.Counted is null)
            {
                amount -= period.Used - (period.LateUsage ?? []).Sum(usage => usage.Amount) + before.LateOf(period.Id);
            }

            if (amount > 0)
            {
                late.Add(new EntitlementLateUsage(period, amount, period.Counted is null ? null : since));
            }
        }

        foreach (var period in earlier)
        {
            AddLate(period, (calculation.EarlierUsage ?? []).Where(usage => usage.Amount > 0 && AgreementPeriods.Holds(period, zone, usage.StartUtc)).OrderBy(usage => usage.StartUtc));
        }

        foreach (var period in closed)
        {
            var own = entries.Where(entry => entry.Raw > 0 && AgreementPeriods.Holds(period, zone, entry.Start)).OrderBy(entry => entry.Start).ThenBy(entry => entry.Index).ToList();

            rows.Add(BalanceOf(period, [.. own.Select(entry => new EntitlementEntryBalance { Usage = entry.Usage, Counted = CountedOf(entry.Raw, period.RoundingMinutes) })]));

            if (calculation.UsageFrom is not { } usageFrom || period.Start >= usageFrom)
            {
                AddLate(period, own.Select(entry => entry.Usage));
            }
        }

        var last = closed.Count == 0 ? null : closed[^1];
        var openStart = last is null || calculation.Start > last.End ? calculation.Start : last.End.AddDays(1);

        // What starts after the last closed period was over is open, on the day after it at the earliest: the agreement's
        // time zone may have changed since.
        var openEntries = last is null ? entries : [.. entries
            .Where(entry => entry.Start >= AgreementPeriods.EndOf(last, zone))
            .Select(entry => (entry.Usage, Date: entry.Date > last.End ? entry.Date : last.End.AddDays(1), entry.Start, entry.Index, entry.Raw))];
        var periods = last is not null && (calculation.End <= last.End || calculation.Through <= last.End)
            ? []
            : PeriodsOf(entitlement.Period, openStart, calculation, openEntries.Select(entry => entry.Date).ToList());
        var carried = (last?.Carried ?? []).Select((amount, index) => new Carried(index - last.Carried.Count, amount.Amount, amount.PeriodsLeft - 1)).ToList();
        var purchases = (entitlement.Purchases ?? []).Select((purchase, index) => new PurchaseState(purchase, index)
        {
            Remaining = Math.Max(0, purchase.Amount - (last?.PurchasesUsed?.GetValueOrDefault(purchase.Id ?? string.Empty) ?? 0)),
        }).ToList();
        var counted = openEntries
            .Where(entry => entry.Raw > 0)
            .OrderBy(entry => entry.Start)
            .ThenBy(entry => entry.Index)
            .Select(entry => (entry.Usage, entry.Date, Amount: before.Take(entry.Usage, CountedOf(entry.Raw, calculation.RoundingMinutes))))
            .Where(entry => entry.Amount > 0)
            .ToList();
        var closable = new List<AgreementClosedPeriod>();

        // An agreement extended after its last period closed goes on with what is left: its amount is given once.
        decimal GivenBy(AgreementClosedPeriod period)
            => period.FromAllowance + adjustments.Where(adjustment => string.Equals(adjustment.CoveredByPeriodId, period.Id, StringComparison.Ordinal)).Sum(adjustment => adjustment.Covered);

        var leftOfTerm = Math.Max(0, entitlement.Amount - closed.AsEnumerable().Reverse().TakeWhile(period => period.Period == EntitlementPeriod.Term).Sum(GivenBy));

        for (var p = 0; p < periods.Count; p++)
        {
            var (start, end, isLast) = periods[p];
            var allowanceLeft = entitlement.Period == EntitlementPeriod.Term ? leftOfTerm : entitlement.Amount;

            // So does one that ended within a month, quarter or year and goes on in it.
            if (p == 0 && entitlement.Period != EntitlementPeriod.Term)
            {
                var calendarStart = CalendarPeriodOf(entitlement.Period, start).Start;
                allowanceLeft = Math.Max(0, allowanceLeft - closed.Where(period => period.Period == entitlement.Period && period.End >= calendarStart).Sum(GivenBy));
            }

            var allowance = unlimited ? (decimal?)null : allowanceLeft;
            var row = new EntitlementPeriodBalance
            {
                Start = start,
                End = end,
                Allowance = allowance,
                CarriedIn = carried.Sum(amount => amount.Remaining),
            };
            var drawn = new List<EntitlementEntryBalance>();

            // Usage logged for a closed period since it closed is drawn first, already rounded as that period did.
            var draws = (p == 0 ? late : [])
                .Select(usage => (Usage: LateEntry(entitlement.Kind, StartOfDayUtc(zone, start), usage.Amount), Date: start, usage.Amount, Late: (DateOnly?)usage.Period.Start))
                .Concat(counted
                    .Where(entry => entry.Date >= start && (end is null || entry.Date <= end))
                    .Select(entry => (entry.Usage, entry.Date, entry.Amount, Late: (DateOnly?)null)));

            foreach (var entry in draws)
            {
                var amount = entry.Amount;
                var left = amount;
                var result = new EntitlementEntryBalance { Usage = entry.Usage, Counted = amount, LateForPeriod = entry.Late };

                if (unlimited)
                {
                    result.FromAllowance = amount;
                    left = 0;
                }
                else
                {
                    foreach (var carry in carried.OrderBy(carry => carry.Origin))
                    {
                        var take = Math.Min(left, carry.Remaining);
                        carry.Remaining -= take;
                        result.FromCarried += take;
                        left -= take;
                    }

                    var fromAllowance = Math.Min(left, allowanceLeft);
                    allowanceLeft -= fromAllowance;
                    result.FromAllowance = fromAllowance;
                    left -= fromAllowance;

                    var purchaseDraws = new List<(string, decimal)>();

                    foreach (var purchase in purchases
                        .Where(purchase => purchase.Remaining > 0 && purchase.Purchase.From <= entry.Date && entry.Date <= purchase.Purchase.To)
                        .OrderBy(purchase => purchase.Purchase.To)
                        .ThenBy(purchase => purchase.Purchase.From)
                        .ThenBy(purchase => purchase.Index))
                    {
                        if (left <= 0)
                        {
                            break;
                        }

                        var take = Math.Min(left, purchase.Remaining);
                        purchase.Remaining -= take;
                        result.FromPurchases += take;
                        purchaseDraws.Add((purchase.Purchase.Id, take));
                        left -= take;
                    }

                    result.PurchaseDraws = purchaseDraws;
                }

                result.Overage = left;
                carried.RemoveAll(carry => carry.Remaining <= 0 && carry.Origin < p);
                drawn.Add(result);
            }

            row.Entries = drawn;
            row.Used = drawn.Sum(entry => entry.Counted);
            row.FromCarried = drawn.Sum(entry => entry.FromCarried);
            row.FromAllowance = drawn.Sum(entry => entry.FromAllowance);
            row.FromPurchases = drawn.Sum(entry => entry.FromPurchases);
            row.Overage = drawn.Sum(entry => entry.Overage);

            // What is still available at the period's end, before anything expires.
            var lastDay = end ?? calculation.Through ?? counted.Select(entry => (DateOnly?)entry.Date).LastOrDefault() ?? start;
            row.Left = unlimited
                ? 0
                : allowanceLeft + carried.Sum(carry => carry.Remaining) + purchases
                    .Where(purchase => purchase.Purchase.From <= lastDay && purchase.Purchase.To >= lastDay)
                    .Sum(purchase => purchase.Remaining);

            // The end of the period: expire what is due, then carry the period's own unused allowance.
            var expired = 0m;

            foreach (var carry in carried.ToList())
            {
                if (isLast || (carry.ExpiresAt is { } expiresAt && expiresAt <= p))
                {
                    expired += carry.Remaining;
                    carried.Remove(carry);
                }
            }

            row.Expired = expired;
            row.CarriedOut = isLast || !RollsOver(entitlement) ? 0 : CarryOut(entitlement, allowanceLeft);

            if (row.CarriedOut > 0)
            {
                carried.Add(new Carried(p, row.CarriedOut, entitlement.Rollover.ExpiresAfterPeriods is { } after ? p + after : null));
            }

            carried.RemoveAll(carry => carry.Remaining <= 0);
            rows.Add(row);

            if (end is { } closes)
            {
                closable.Add(new AgreementClosedPeriod
                {
                    Id = PeriodId(calculation.AgreementId, entitlement.Id, start),
                    EntitlementId = entitlement.Id,
                    EntitlementName = entitlement.Name,
                    Kind = entitlement.Kind,
                    Period = entitlement.Period,
                    Start = start,
                    End = closes,
                    StartUtc = p == 0 && last is not null && last.End.AddDays(1) == start ? AgreementPeriods.EndOf(last, zone) : StartOfDayUtc(zone, start),
                    EndUtc = StartOfDayUtc(zone, closes.AddDays(1)),
                    RoundingMinutes = calculation.RoundingMinutes,
                    Allowance = allowance,
                    CarriedIn = row.CarriedIn,
                    Used = row.Used,
                    FromCarried = row.FromCarried,
                    FromAllowance = row.FromAllowance,
                    FromPurchases = row.FromPurchases,
                    Overage = row.Overage,
                    OverageRate = entitlement.OverageRate,
                    Currency = calculation.Currency,
                    CarriedOut = row.CarriedOut,
                    Expired = row.Expired,
                    Left = row.Left,
                    LateUsage = p == 0 ? [.. late.Select(usage => new AgreementLateUsage { PeriodId = usage.Period.Id, PeriodStart = usage.Period.Start, Amount = usage.Amount })] : [],
                    Counted =
                    [
                        .. p == 0 ? late.SelectMany(usage => usage.Counted ?? []) : [],
                        .. drawn.Where(entry => entry.LateForPeriod is null).Select(entry => Counted(entry.Usage, entry.Counted)),
                    ],
                    Carried = [.. carried.OrderBy(carry => carry.Origin).Select(carry => new AgreementCarriedAmount { Amount = carry.Remaining, PeriodsLeft = carry.ExpiresAt - p })],
                    PurchasesUsed = purchases
                        .Where(purchase => !string.IsNullOrEmpty(purchase.Purchase.Id) && purchase.Remaining < purchase.Purchase.Amount)
                        .ToDictionary(purchase => purchase.Purchase.Id, purchase => purchase.Purchase.Amount - purchase.Remaining, StringComparer.Ordinal),
                });
            }
        }

        var asOf = rows.Count == 0
            ? calculation.Through ?? DateOnly.MinValue
            : rows[^1].End ?? calculation.Through ?? counted.Select(entry => (DateOnly?)entry.Date).LastOrDefault() ?? rows[^1].Start;

        IReadOnlyList<EntitlementLateUsage> notCounted = periods.Count == 0 && calculation.End <= last?.End ? late : [];

        return new EntitlementResult
        {
            Periods = rows,
            Purchases = SummarizePurchases(entitlement, purchases, asOf),
            Closable = closable,
            LateUsage = notCounted.Sum(usage => usage.Amount),
            Late = notCounted,
        };
    }

    /// <summary>
    /// Makes the id of a period, the same however often it is computed.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="entitlementId">The entitlement.</param>
    /// <param name="start">The period's first day.</param>
    /// <returns>The id.</returns>
    public static string PeriodId(string agreementId, string entitlementId, DateOnly start)
        => FormattableString.Invariant($"{agreementId}:{entitlementId}:{start:yyyy-MM-dd}");

    /// <summary>
    /// Rounds an entry of time up to the agreement's rounding, after rounding it to six decimals as the agreements'
    /// hours always have.
    /// </summary>
    /// <param name="minutes">The minutes.</param>
    /// <param name="roundingMinutes">What to round up to; 0 keeps the minutes.</param>
    /// <returns>The minutes counted.</returns>
    public static decimal Round(decimal minutes, int roundingMinutes)
    {
        if (minutes <= 0)
        {
            return 0;
        }

        var exact = Math.Round(minutes, 6);

        return roundingMinutes <= 0 ? exact : Math.Ceiling(exact / roundingMinutes) * roundingMinutes;
    }

    /// <summary>
    /// Gives the calendar period of an entitlement's kind that holds a day.
    /// </summary>
    /// <param name="period">The period kind; <see cref="EntitlementPeriod.Term"/> has no calendar period.</param>
    /// <param name="date">The day.</param>
    /// <returns>The first and last day.</returns>
    public static (DateOnly Start, DateOnly End) CalendarPeriodOf(EntitlementPeriod period, DateOnly date)
    {
        var start = period switch
        {
            EntitlementPeriod.Quarter => new DateOnly(date.Year, ((date.Month - 1) / 3 * 3) + 1, 1),
            EntitlementPeriod.Year => new DateOnly(date.Year, 1, 1),
            _ => new DateOnly(date.Year, date.Month, 1),
        };
        var next = period switch
        {
            EntitlementPeriod.Quarter => start.AddMonths(3),
            EntitlementPeriod.Year => start.AddYears(1),
            _ => start.AddMonths(1),
        };

        return (start, next.AddDays(-1));
    }

    private static List<(DateOnly Start, DateOnly? End, bool IsLast)> PeriodsOf(EntitlementPeriod period, DateOnly? firstDay, EntitlementCalculation calculation, List<DateOnly> usageDates)
    {
        var earliest = usageDates.Count == 0 ? (DateOnly?)null : usageDates.Min();
        var latest = usageDates.Count == 0 ? (DateOnly?)null : usageDates.Max();
        var first = firstDay ?? earliest;

        if (first is null)
        {
            return [];
        }

        if (period == EntitlementPeriod.Term)
        {
            return [(first.Value, calculation.End, calculation.End is not null)];
        }

        var last = calculation.Through ?? calculation.End ?? latest ?? first.Value;
        var periods = new List<(DateOnly, DateOnly?, bool)>();

        for (var (start, end) = CalendarPeriodOf(period, first.Value); start <= last; (start, end) = CalendarPeriodOf(period, end.AddDays(1)))
        {
            var clippedStart = firstDay > start ? firstDay.Value : start;
            var isLast = calculation.End is { } agreementEnd && agreementEnd <= end;
            var clippedEnd = isLast ? calculation.End.Value : end;

            periods.Add((clippedStart, clippedEnd, isLast));

            if (isLast)
            {
                break;
            }
        }

        return periods;
    }

    private static EntitlementPeriodBalance BalanceOf(AgreementClosedPeriod period, IReadOnlyList<EntitlementEntryBalance> entries)
        => new()
        {
            ClosedPeriodId = period.Id,
            Start = period.Start,
            End = period.End,
            Allowance = period.Allowance,
            CarriedIn = period.CarriedIn,
            Used = period.Used,
            FromCarried = period.FromCarried,
            FromAllowance = period.FromAllowance,
            FromPurchases = period.FromPurchases,
            CarriedOut = period.CarriedOut,
            Expired = period.Expired,
            Overage = period.Overage,
            Left = period.Left,
            Entries = entries,
        };

    // Hours and unlimited work both take time.
    internal static AgreementUsageUnit UnitOf(EntitlementKind kind)
        => kind switch
        {
            EntitlementKind.Money => AgreementUsageUnit.Money,
            EntitlementKind.Incidents => AgreementUsageUnit.Incidents,
            _ => AgreementUsageUnit.Minutes,
        };

    /// <summary>
    /// Gives what an entry of usage is known by, wherever its provider reports it.
    /// </summary>
    /// <param name="unit">The entry's unit.</param>
    /// <param name="source">Its provider.</param>
    /// <param name="entryId">Its own id there, if it has one.</param>
    /// <param name="sourceRef">What it was spent on.</param>
    /// <param name="startUtc">When it started, in UTC.</param>
    /// <returns>The key.</returns>
    internal static string KeyOf(AgreementUsageUnit unit, string source, string entryId, string sourceRef, DateTime startUtc)
        => string.IsNullOrEmpty(entryId)
            ? FormattableString.Invariant($"{unit}|{source}|{sourceRef}@{startUtc:yyyyMMddHHmmss}")
            : FormattableString.Invariant($"{unit}|{source}#{entryId}");

    private static AgreementCountedUsage Counted(AgreementUsage usage, decimal amount)
        => new()
        {
            Source = usage.Source,
            EntryId = usage.EntryId,
            SourceRef = usage.SourceRef,
            StartUtc = usage.StartUtc,
            Amount = amount,
        };

    private static AgreementUsage LateEntry(EntitlementKind kind, DateTime startUtc, decimal amount)
        => kind switch
        {
            EntitlementKind.Money => new AgreementUsage { StartUtc = startUtc, Unit = AgreementUsageUnit.Money, Quantity = amount },
            EntitlementKind.Incidents => new AgreementUsage { StartUtc = startUtc, Unit = AgreementUsageUnit.Incidents, Quantity = amount },
            _ => new AgreementUsage { StartUtc = startUtc, Minutes = (double)amount },
        };

    private static bool RollsOver(AgreementEntitlement entitlement)
        => entitlement.Period != EntitlementPeriod.Term
            && entitlement.Kind != EntitlementKind.Unlimited
            && entitlement.Rollover is { Mode: not RolloverMode.None };

    private static decimal CarryOut(AgreementEntitlement entitlement, decimal unused)
    {
        if (unused <= 0)
        {
            return 0;
        }

        if (entitlement.Rollover.Mode != RolloverMode.CarryCapped)
        {
            return unused;
        }

        var cap = entitlement.Amount * entitlement.Rollover.CapPercent.GetValueOrDefault() / 100m;
        var scale = entitlement.Kind == EntitlementKind.Money ? 100m : 1m;

        return Math.Min(unused, Math.Floor(cap * scale) / scale);
    }

    private static List<EntitlementPurchaseBalance> SummarizePurchases(AgreementEntitlement entitlement, List<PurchaseState> purchases, DateOnly asOf)
    {
        if (purchases.Count == 0)
        {
            purchases = [.. (entitlement.Purchases ?? []).Select((purchase, index) => new PurchaseState(purchase, index))];
        }

        return [.. purchases.Select(state => state.Purchase.To < asOf
            ? new EntitlementPurchaseBalance(state.Purchase.Id, state.Purchase.Amount, state.Purchase.Amount - state.Remaining, 0, state.Remaining)
            : new EntitlementPurchaseBalance(state.Purchase.Id, state.Purchase.Amount, state.Purchase.Amount - state.Remaining, state.Remaining, 0))];
    }

    private static DateOnly DayOf(DateTimeZone zone, DateTime utc)
    {
        var date = Instant.FromDateTimeUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).InZone(zone).Date;

        return new DateOnly(date.Year, date.Month, date.Day);
    }

    private static DateTime StartOfDayUtc(DateTimeZone zone, DateOnly date)
        => zone.AtStartOfDay(LocalDate.FromDateOnly(date)).ToDateTimeUtc();

    // What closed periods and late adjustments counted already, by entry.
    private sealed class CountedBefore
    {
        private readonly Dictionary<string, decimal> _entries = new(StringComparer.Ordinal);
        private readonly Dictionary<string, decimal> _late = new(StringComparer.Ordinal);

        public CountedBefore(IEnumerable<AgreementClosedPeriod> periods, IEnumerable<AgreementLateAdjustment> adjustments, EntitlementKind kind)
        {
            var unit = UnitOf(kind);

            foreach (var period in periods.Where(period => UnitOf(period.Kind) == unit))
            {
                Add(unit, period.Counted);

                foreach (var usage in period.LateUsage ?? [])
                {
                    AddLate(usage.PeriodId, usage.Amount);
                }
            }

            foreach (var adjustment in adjustments.Where(adjustment => UnitOf(adjustment.Kind) == unit))
            {
                Add(unit, adjustment.Counted);
                AddLate(adjustment.PeriodId, adjustment.Amount);
            }
        }

        // What an entry counts that nothing counted yet. Entries that can't be told apart share what was counted.
        public decimal Take(AgreementUsage usage, decimal amount)
        {
            var key = KeyOf(usage.Unit, usage.Source, usage.EntryId, usage.SourceRef, usage.StartUtc);
            var taken = Math.Min(amount, _entries.GetValueOrDefault(key));

            if (taken > 0)
            {
                _entries[key] -= taken;
            }

            return amount - taken;
        }

        public decimal LateOf(string periodId)
            => _late.GetValueOrDefault(periodId ?? string.Empty);

        private void Add(AgreementUsageUnit unit, List<AgreementCountedUsage> counted)
        {
            foreach (var item in counted ?? [])
            {
                var key = KeyOf(unit, item.Source, item.EntryId, item.SourceRef, item.StartUtc);
                _entries[key] = _entries.GetValueOrDefault(key) + item.Amount;
            }
        }

        private void AddLate(string periodId, decimal amount)
            => _late[periodId ?? string.Empty] = LateOf(periodId) + amount;
    }

    private sealed class Carried
    {
        public Carried(int origin, decimal remaining, int? expiresAt)
        {
            Origin = origin;
            Remaining = remaining;
            ExpiresAt = expiresAt;
        }

        public int Origin { get; }

        public decimal Remaining { get; set; }

        public int? ExpiresAt { get; }
    }

    private sealed class PurchaseState
    {
        public PurchaseState(EntitlementPurchase purchase, int index)
        {
            Purchase = purchase;
            Index = index;
            Remaining = purchase.Amount;
        }

        public EntitlementPurchase Purchase { get; }

        public int Index { get; }

        public decimal Remaining { get; set; }
    }
}
