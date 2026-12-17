using System.Globalization;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Agreements.Billing;

/// <summary>
/// The prepaid revenue of agreements, for the accounting sync (plan M18, decision D-09: the site recognizes no revenue,
/// it exports what was prepaid and what of it was used). A block of hours or a retainer is paid before the work: its
/// recurring fee and its top-ups post to deferred revenue. At the end of each period of a prepaid entitlement the units
/// used, and those that expired unused, are valued at what the customer paid for a unit and exported once, so finance
/// releases them from deferred revenue in the accounting package.
/// </summary>
/// <remarks>
/// Each unit is valued at what paid for it. A unit of the period's allowance (or carried from an earlier one) was paid by
/// the recurring fee: the agreement's fee for one period over the period's allowance, when the agreement has a single
/// prepaid entitlement. A unit of a top-up was paid by the top-up: its price over its amount. Money is valued at itself.
/// Usage beyond what was prepaid is overage, billed on its own, and not released.
/// </remarks>
public sealed class AgreementPrepaidRevenueSource : IPrepaidRevenueSource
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
    private readonly IBillableItemManager _billableItems;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementPrepaidRevenueSource"/> class.
    /// </summary>
    public AgreementPrepaidRevenueSource(ISession session, IAgreementManager agreements, IAgreementBalanceService balances, IBillableItemManager billableItems)
    {
        _session = session;
        _agreements = agreements;
        _balances = balances;
        _billableItems = billableItems;
    }

    /// <inheritdoc/>
    public async Task<bool> IsPrepaidAsync(Invoice invoice, DocumentLine line, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(line);

        if (string.IsNullOrEmpty(line.SourceId))
        {
            return false;
        }

        // A recurring line of the agreement's plan: "{agreementId}:{additionId}".
        if (string.Equals(line.SourceType, AgreementBillingService.SourceType, StringComparison.Ordinal))
        {
            var separator = line.SourceId.IndexOf(':', StringComparison.Ordinal);
            var agreementId = separator > 0 ? line.SourceId[..separator] : line.SourceId;
            var agreement = await _agreements.FindByIdAsync(agreementId, cancellationToken);

            return IsPrepaid(agreement);
        }

        // A billable item on the invoice: a top-up of an agreement is prepaid, whatever the agreement's kind. Overage and
        // milestones are earned when billed.
        if (line.SourceType?.StartsWith("billable:", StringComparison.Ordinal) == true)
        {
            var item = await _billableItems.FindByIdAsync(line.SourceId, cancellationToken);

            return item is { Kind: DocumentLineKind.Fee, PeriodStart: null } &&
                !string.IsNullOrEmpty(item.AgreementId) &&
                string.Equals(item.SourceType, AgreementBillingService.SourceType, StringComparison.Ordinal);
        }

        return false;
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

            foreach (var balance in await _balances.GetEntitlementBalancesAsync(agreement, to, cancellationToken))
            {
                usage.AddRange(UsageOf(agreement, balance, from, to));
            }
        }

        return usage;
    }

    /// <summary>
    /// The usage of an entitlement in its periods that ended between two days, valued at what a unit was prepaid.
    /// </summary>
    internal static IEnumerable<PrepaidUsage> UsageOf(Agreement agreement, EntitlementBalance balance, DateOnly from, DateOnly to)
    {
        var entitlement = balance.Entitlement;

        if (entitlement is null)
        {
            yield break;
        }

        // The allowance was paid by the recurring fee, a top-up by its own price.
        var feeRate = RateOf(agreement, entitlement);
        var topUpRate = PurchaseRateOf(entitlement);

        if (feeRate is null && topUpRate is null)
        {
            yield break;
        }

        foreach (var period in balance.Periods)
        {
            if (period.End is not { } end || end < from || end > to)
            {
                continue;
            }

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
    /// What one unit of an entitlement's allowance was prepaid at by the recurring fee (a minute for hours), or
    /// <see langword="null"/> when it can't be told.
    /// </summary>
    internal static decimal? RateOf(Agreement agreement, AgreementEntitlement entitlement)
    {
        switch (entitlement.Kind)
        {
            case EntitlementKind.Money:
                return 1m;
            case EntitlementKind.Hours or EntitlementKind.Incidents:
                break;
            default:
                return null;
        }

        // The recurring fee prepays the allowance only when it is the agreement's one prepaid entitlement.
        var prepaid = agreement.Entitlements.Count(item => item.Kind is EntitlementKind.Hours or EntitlementKind.Incidents or EntitlementKind.Money);

        if (prepaid != 1 || entitlement.Amount <= 0m || agreement.Additions is not { Count: > 0 })
        {
            return null;
        }

        var months = MonthsOf(entitlement.Period, agreement);

        if (months <= 0m)
        {
            return null;
        }

        var fee = agreement.Additions.Sum(addition => addition.Quantity * addition.UnitPrice * months / MonthsOf(addition.Frequency));

        return fee > 0m ? fee / entitlement.Amount : null;
    }

    private static decimal MonthsOf(AdditionFrequency frequency)
        => frequency switch
        {
            AdditionFrequency.Quarter => 3m,
            AdditionFrequency.Year => 12m,
            _ => 1m,
        };

    private static decimal MonthsOf(EntitlementPeriod period, Agreement agreement)
        => period switch
        {
            EntitlementPeriod.Month => 1m,
            EntitlementPeriod.Quarter => 3m,
            EntitlementPeriod.Year => 12m,

            // A block for the whole term is prepaid by the fees of the whole term.
            _ when agreement.EndDate is { } end => ((end.Year - agreement.StartDate.Year) * 12) + end.Month - agreement.StartDate.Month + 1,
            _ => 0m,
        };

    private static bool IsPrepaid(Agreement agreement)
        => agreement is not null && _prepaidKinds.Contains(agreement.Kind, StringComparer.Ordinal);
}
