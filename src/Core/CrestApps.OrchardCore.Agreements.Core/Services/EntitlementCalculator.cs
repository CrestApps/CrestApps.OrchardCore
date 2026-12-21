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
}

/// <summary>
/// Computes an entitlement's balance from usage (plan M09 C; decision D-06): calendar periods in the agreement's time
/// zone, each entry rounded and drawn in start order from carried amounts (oldest first), then the period's allowance,
/// then purchases valid on its day (earliest end first), then overage; unused allowance carried, capped and expired as
/// the rollover says. Pure: the same usage always gives the same balance.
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

        var periods = PeriodsOf(entitlement.Period, calculation, entries.Select(entry => entry.Date).ToList());
        var rows = new List<EntitlementPeriodBalance>(periods.Count);
        var carried = new List<Carried>();
        var purchases = (entitlement.Purchases ?? []).Select((purchase, index) => new PurchaseState(purchase, index)).ToList();
        var counted = entries
            .Where(entry => entry.Raw > 0)
            .OrderBy(entry => entry.Start)
            .ThenBy(entry => entry.Index)
            .ToList();

        for (var p = 0; p < periods.Count; p++)
        {
            var (start, end, isLast) = periods[p];
            var allowance = unlimited ? (decimal?)null : entitlement.Amount;
            var allowanceLeft = entitlement.Amount;
            var row = new EntitlementPeriodBalance
            {
                Start = start,
                End = end,
                Allowance = allowance,
                CarriedIn = carried.Sum(amount => amount.Remaining),
            };
            var drawn = new List<EntitlementEntryBalance>();

            foreach (var entry in counted.Where(entry => entry.Date >= start && (end is null || entry.Date <= end)))
            {
                var amount = timed ? Round(entry.Raw, calculation.RoundingMinutes) : entry.Raw;
                var left = amount;
                var result = new EntitlementEntryBalance { Usage = entry.Usage, Counted = amount };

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

                    var draws = new List<(string, decimal)>();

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
                        draws.Add((purchase.Purchase.Id, take));
                        left -= take;
                    }

                    result.PurchaseDraws = draws;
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
        }

        var asOf = rows.Count == 0
            ? calculation.Through ?? DateOnly.MinValue
            : rows[^1].End ?? calculation.Through ?? counted.Select(entry => (DateOnly?)entry.Date).LastOrDefault() ?? rows[^1].Start;

        return new EntitlementResult
        {
            Periods = rows,
            Purchases = SummarizePurchases(entitlement, purchases, asOf),
        };
    }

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

    private static List<(DateOnly Start, DateOnly? End, bool IsLast)> PeriodsOf(EntitlementPeriod period, EntitlementCalculation calculation, List<DateOnly> usageDates)
    {
        var earliest = usageDates.Count == 0 ? (DateOnly?)null : usageDates.Min();
        var latest = usageDates.Count == 0 ? (DateOnly?)null : usageDates.Max();
        var first = calculation.Start ?? earliest;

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
            var clippedStart = calculation.Start is { } agreementStart && agreementStart > start ? agreementStart : start;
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
