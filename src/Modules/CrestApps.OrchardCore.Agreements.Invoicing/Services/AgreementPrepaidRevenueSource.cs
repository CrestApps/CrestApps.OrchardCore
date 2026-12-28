using System.Globalization;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Parties.Models;
using YesSql;
using YesSql.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// The prepaid revenue of agreements, for the accounting sync: the site recognizes no revenue,
/// it exports what was prepaid and what of it was used. A block of hours or a retainer is paid before the work: its
/// recurring fee and its top-ups post to deferred revenue. At the end of each period of a prepaid entitlement the units
/// used, and those that expired unused, are valued at what the customer paid for a unit and exported once, so finance
/// releases them from deferred revenue in the accounting package.
/// </summary>
/// <remarks>
/// Each unit is valued at what paid for it. A unit of the period's allowance (or carried from an earlier one) was paid by
/// the recurring fee: what Agreement Billing worked out for the days of the period over the period's allowance, when the
/// agreement has a single prepaid entitlement. A unit of a top-up was paid by the top-up: its price over its amount. Money is valued at itself.
/// Usage beyond what was prepaid is overage, billed on its own, and not released.
/// </remarks>
internal sealed class AgreementPrepaidRevenueSource : IPrepaidRevenueSource
{
    private static readonly string[] _prepaidKinds = [AgreementKinds.BlockHours, AgreementKinds.Retainer];
    private static readonly string[] _billedStatuses =
    [
        nameof(AgreementStatus.Active),
        nameof(AgreementStatus.Paused),
        nameof(AgreementStatus.Expired),
        nameof(AgreementStatus.Canceled),
        nameof(AgreementStatus.Renewed),
    ];

    private readonly ISession _session;
    private readonly IAgreementManager _agreements;
    private readonly IAgreementBalanceService _balances;
    private readonly AgreementBillingStore _records;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementPrepaidRevenueSource"/> class.
    /// </summary>
    public AgreementPrepaidRevenueSource(ISession session, IAgreementManager agreements, IAgreementBalanceService balances, AgreementBillingStore records)
    {
        _session = session;
        _agreements = agreements;
        _balances = balances;
        _records = records;
    }

    /// <inheritdoc/>
    public async Task<bool> IsPrepaidAsync(Invoice invoice, DocumentLine line, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(line);

        if (!string.Equals(line.SourceType, AgreementsConstants.RecordKind, StringComparison.Ordinal) || string.IsNullOrEmpty(line.SourceId))
        {
            return false;
        }

        // A line of an agreement: "{agreementId}|{key of the charge}".
        var separator = line.SourceId.IndexOf('|', StringComparison.Ordinal);

        if (separator <= 0)
        {
            return false;
        }

        var agreementId = line.SourceId[..separator];
        var key = line.SourceId[(separator + 1)..];
        var record = await _records.FindByIdAsync(agreementId, cancellationToken);

        return record?.Charges.Find(charge => string.Equals(charge.Key, key, StringComparison.Ordinal))?.Kind switch
        {
            // A top-up is prepaid whatever the agreement's kind; overage and milestones are earned when billed.
            AgreementBillingChargeKind.TopUp => true,
            AgreementBillingChargeKind.RecurringLine => IsPrepaid(await _agreements.FindByIdAsync(agreementId, cancellationToken)),
            _ => false,
        };
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<PrepaidUsage>> ListUsageAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        var agreements = await _session.Query<Agreement, AgreementIndex>(
            index => index.Kind.IsIn(_prepaidKinds) && index.Status.IsIn(_billedStatuses),
            collection: AgreementsConstants.CollectionName).ListAsync(cancellationToken);

        var usage = new List<PrepaidUsage>();

        foreach (var agreement in agreements)
        {
            if (string.IsNullOrEmpty(agreement.AccountId) || agreement.StartDate > to)
            {
                continue;
            }

            var charges = (await _records.FindByIdAsync(agreement.ItemId, cancellationToken))?.Charges ?? [];

            foreach (var balance in await _balances.GetEntitlementBalancesAsync(agreement, to, cancellationToken))
            {
                usage.AddRange(UsageOf(agreement, balance, charges, from, to));
            }
        }

        return usage;
    }

    /// <summary>
    /// The usage of an entitlement in its periods that ended between two days, valued at what a unit was prepaid.
    /// </summary>
    internal static IEnumerable<PrepaidUsage> UsageOf(Agreement agreement, EntitlementBalance balance, IReadOnlyCollection<AgreementBillingCharge> charges, DateOnly from, DateOnly to)
    {
        var entitlement = balance.Entitlement;

        if (entitlement is null)
        {
            yield break;
        }

        // The allowance was paid by the recurring fee, a top-up by its own price.
        var topUpRate = PurchaseRateOf(entitlement);

        foreach (var period in balance.Periods)
        {
            if (period.End is not { } end || end < from || end > to)
            {
                continue;
            }

            var feeRate = RateOf(agreement, entitlement, period, charges);
            var fromFee = feeRate is null ? 0m : period.FromAllowance + period.FromCarried;
            var fromTopUps = topUpRate is null ? 0m : period.FromPurchases;
            var used = fromFee + fromTopUps;

            // What the period gave and neither used nor carried on is gone, as are the carried amounts that expired.
            var expired = feeRate is null ? 0m : period.Expired + Math.Max(0m, (period.Allowance ?? 0m) - period.FromAllowance - period.CarriedOut);
            var amount = CurrencyScale.Round(((fromFee + expired) * (feeRate ?? 0m)) + (fromTopUps * (topUpRate ?? 0m)), agreement.Currency);

            if (amount <= 0m)
            {
                continue;
            }

            var hours = entitlement.Kind == EntitlementKind.Hours;

            yield return new PrepaidUsage
            {
                Key = string.Create(CultureInfo.InvariantCulture, $"{agreement.ItemId}:{entitlement.Id}:{period.Start:yyyy-MM-dd}"),
                AgreementId = agreement.ItemId,
                AgreementNumber = agreement.Number,
                PartyId = new PartyRef(PartyKinds.Account, agreement.AccountId).ToString(),
                EntitlementName = entitlement.Name,
                PeriodStart = period.Start,
                PeriodEnd = end,
                Used = hours ? Math.Round(used / 60m, 2) : used,
                Expired = hours ? Math.Round(expired / 60m, 2) : expired,
                Unit = entitlement.Kind switch
                {
                    EntitlementKind.Hours => "Hours",
                    EntitlementKind.Money => agreement.Currency,
                    _ => "Incidents",
                },
                Currency = agreement.Currency,
                Amount = amount,
            };
        }
    }

    /// <summary>
    /// What one unit of a top-up of an entitlement was prepaid at (a minute for hours): the top-up's price over its
    /// amount, or <see langword="null"/> when it has no price.
    /// </summary>
    internal static decimal? PurchaseRateOf(AgreementEntitlement entitlement)
        => entitlement.Kind switch
        {
            EntitlementKind.Money => 1m,
            EntitlementKind.Hours or EntitlementKind.Incidents when entitlement.TopUp is { Price: > 0m, Amount: > 0m } topUp => topUp.Price / topUp.Amount,
            _ => null,
        };

    /// <summary>
    /// What one unit of a period's allowance was prepaid at by the recurring fee (a minute for hours), or
    /// <see langword="null"/> when it can't be told.
    /// </summary>
    internal static decimal? RateOf(Agreement agreement, AgreementEntitlement entitlement, EntitlementPeriodBalance period, IReadOnlyCollection<AgreementBillingCharge> charges)
    {
        if (entitlement.Kind == EntitlementKind.Money)
        {
            return 1m;
        }

        // The recurring fee prepays the allowance only when it is the agreement's one prepaid entitlement.
        if (entitlement.Kind is not (EntitlementKind.Hours or EntitlementKind.Incidents)
            || agreement.Entitlements.Count(item => item.Kind is EntitlementKind.Hours or EntitlementKind.Incidents or EntitlementKind.Money) != 1
            || period.Allowance is not > 0m
            || period.End is not { } end)
        {
            return null;
        }

        var fee = charges
            .Where(charge => charge.Kind == AgreementBillingChargeKind.RecurringLine && !charge.IsWaived)
            .Sum(charge => AmountIn(charge, period.Start, end));

        return fee > 0m ? fee / period.Allowance.Value : null;
    }

    // What of a charge is for the days of a period, by the day: a yearly fee pays for each of its months.
    private static decimal AmountIn(AgreementBillingCharge charge, DateOnly start, DateOnly end)
    {
        if (charge.ServiceStart is not { } first || charge.ServiceEnd is not { } last || last < start || first > end)
        {
            return 0m;
        }

        var days = Math.Min(last.DayNumber, end.DayNumber) - Math.Max(first.DayNumber, start.DayNumber) + 1;

        return charge.Amount * days / (last.DayNumber - first.DayNumber + 1);
    }

    private static bool IsPrepaid(Agreement agreement)
        => agreement is not null && _prepaidKinds.Contains(agreement.Kind, StringComparer.Ordinal);
}
