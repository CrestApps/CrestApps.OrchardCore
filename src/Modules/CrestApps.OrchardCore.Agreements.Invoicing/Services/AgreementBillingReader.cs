using CrestApps.Core;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Currencies;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Works out what an agreement has to bill: what its terms come to, less what is written down as billed. It changes
/// nothing, so it is asked again whenever something may be due.
/// </summary>
internal sealed class AgreementBillingReader
{
    private const string OveragePrefix = "overage:";
    private const string MilestonePrefix = "milestone:";
    private const string TopUpPrefix = "topup:";

    private readonly IAgreementManager _agreements;
    private readonly IAgreementAmendmentService _amendments;
    private readonly IAgreementVersionService _versions;
    private readonly AgreementBillingStore _records;
    private readonly IEnumerable<IAdditionQuantitySource> _sources;
    private readonly IStringLocalizer S;

    public AgreementBillingReader(
        IAgreementManager agreements,
        IAgreementAmendmentService amendments,
        IAgreementVersionService versions,
        AgreementBillingStore records,
        IEnumerable<IAdditionQuantitySource> sources,
        IStringLocalizer<AgreementBillingReader> stringLocalizer)
    {
        _agreements = agreements;
        _amendments = amendments;
        _versions = versions;
        _records = records;
        _sources = sources;
        S = stringLocalizer;
    }

    /// <summary>
    /// Tells how an agreement is collected: as its terms say, or as the site did when its billing started.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="record">What was billed of it.</param>
    /// <returns>How it is collected.</returns>
    public static AgreementCollectionMode CollectionModeOf(Agreement agreement, AgreementBillingRecord record)
        => agreement.TryGet<AgreementBillingTerms>(out var terms) && terms.CollectionMode is { } mode ? mode : record.DefaultCollectionMode;

    /// <summary>
    /// Tells whether an agreement ended.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <returns>Whether it did.</returns>
    public static bool HasEnded(Agreement agreement)
        => agreement.Status is AgreementStatus.Expired or AgreementStatus.Renewed or AgreementStatus.Canceled;

    /// <summary>
    /// Gives the key of a milestone.
    /// </summary>
    /// <param name="milestoneId">The milestone.</param>
    /// <returns>The key.</returns>
    public static string KeyOfMilestone(string milestoneId)
        => MilestonePrefix + milestoneId;

    /// <summary>
    /// Gives the key of a top-up.
    /// </summary>
    /// <param name="purchaseId">Its purchase.</param>
    /// <returns>The key.</returns>
    public static string KeyOfTopUp(string purchaseId)
        => TopUpPrefix + purchaseId;

    /// <summary>
    /// Works out what an agreement has to bill on a day. While it isn't active nothing is, but what was due before a
    /// suspension is once it is resumed.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="record">What was billed of it.</param>
    /// <param name="today">The day, in the site's time zone.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What is due.</returns>
    public async Task<AgreementBillingDue> ReadAsync(Agreement agreement, AgreementBillingRecord record, DateOnly today, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);
        ArgumentNullException.ThrowIfNull(record);

        var due = new AgreementBillingDue();

        if (agreement.Status != AgreementStatus.Active && !HasEnded(agreement))
        {
            return due;
        }

        if (string.IsNullOrEmpty(record.Currency))
        {
            due.Problems.Add(S["The agreement has no currency, and Invoicing has no default one, so nothing is billed."]);

            return due;
        }

        if (!string.IsNullOrEmpty(agreement.Currency) && !string.Equals(agreement.Currency, record.Currency, StringComparison.OrdinalIgnoreCase))
        {
            due.Problems.Add(S["The agreement was billed in {0} and is now in {1}, so nothing more is billed. Set the currency back, or end this agreement and start another.", record.Currency, agreement.Currency]);

            return due;
        }

        await AddLinesAsync(due, agreement, record, today, cancellationToken);
        AddOverage(due, agreement, record, today);
        AddMilestones(due, agreement, record, today);

        var purchases = (agreement.Entitlements ?? []).SelectMany(entitlement => entitlement.Purchases ?? []).Select(purchase => KeyOfTopUp(purchase.Id)).ToHashSet(StringComparer.Ordinal);

        // A top-up that failed after its price was written down added nothing, so it is only billed with its purchase.
        foreach (var charge in record.Charges.Where(charge => charge.Kind == AgreementBillingChargeKind.TopUp && charge.Amount > 0 && charge.InvoiceId is null && !charge.IsWaived && purchases.Contains(charge.Key)))
        {
            due.Items.Add(new AgreementBillingItem(charge, null, null, charge.Amount, null, null));
        }

        return due;
    }

    private async Task AddLinesAsync(AgreementBillingDue due, Agreement agreement, AgreementBillingRecord record, DateOnly today, CancellationToken cancellationToken)
    {
        var timeline = AgreementTermsTimeline.Of(agreement, await _amendments.ListAsync(agreement.ItemId, cancellationToken), today);
        var periods = AgreementBillingCalculator.PeriodsOf(agreement, timeline, await IsRenewedAsync(agreement, cancellationToken), today);
        var handedOver = await PeriodsOfEarlierVersionsAsync(agreement, record, periods, today, cancellationToken);
        var billed = record.Charges.ToLookup(charge => charge.Key, StringComparer.Ordinal);

        foreach (var period in periods)
        {
            var before = billed[period.Key].ToList();

            if (before.Count == 0 && (period.DueDate > today || period.DueDate < record.BillFrom || handedOver.Contains(period.Key))
                || before.Count > 0 && period.IsWhole)
            {
                continue;
            }

            decimal? quantity = null;

            if (!string.IsNullOrEmpty(period.Terms.QuantitySource))
            {
                quantity = before.Count > 0
                    ? before[0].Quantity
                    : await AgreementAdditionCalculator.ReadQuantityAsync(agreement, period.Terms, today, _sources, cancellationToken);

                if (quantity is null)
                {
                    due.Problems.Add(S["The quantity of '{0}' couldn't be read, so it isn't billed yet.", DescriptionOf(period.Terms)]);

                    continue;
                }
            }

            var target = AgreementBillingCalculator.AmountOf(period, quantity, record.Currency);
            var sum = before.Sum(charge => charge.Amount);
            var amount = target - sum;
            var charge = new AgreementBillingCharge
            {
                Key = period.Key,
                Kind = AgreementBillingChargeKind.RecurringLine,
                Description = DescriptionOf(period.Terms),
                Quantity = quantity ?? period.Terms.Quantity,
                Amount = amount,
                ServiceStart = period.Days[0].First,
                ServiceEnd = period.Days[^1].Last,
                DueDate = before.Count == 0 ? period.DueDate : today,
            };

            if (amount == 0)
            {
                if (before.Count == 0 && quantity is not null)
                {
                    due.Nothing.Add(charge);
                }

                continue;
            }

            // Less than was billed is credited; a line that takes off, such as a discount, is billed below zero.
            if (amount < 0 && sum > 0)
            {
                due.Credits.Add(new AgreementBillingCredit(period.Key, charge.Description, -amount, today));

                continue;
            }

            var unitPrice = period.Terms.UnitPrice;
            var isWhole = before.Count == 0 && CurrencyScale.Round(charge.Quantity * unitPrice, record.Currency) == amount;
            var note = before.Count > 0
                ? S["Change during the period"].Value
                : period.IsWhole || period.DayCount == period.Length ? null : S["{0} of {1} days", period.DayCount, period.Length].Value;

            due.Items.Add(new AgreementBillingItem(charge, period.PlanKey, period.Terms.ProductId, isWhole ? unitPrice : amount, null, note));
        }

        // A period that no longer runs at all, such as after the agreement's start was moved, was billed for nothing.
        var running = periods.Select(period => period.Key).ToHashSet(StringComparer.Ordinal);

        foreach (var charges in billed.Where(charges => !running.Contains(charges.Key) && charges.First().Kind == AgreementBillingChargeKind.RecurringLine))
        {
            if (charges.Sum(charge => charge.Amount) is > 0 and var amount && !IsBilledWhole(timeline, charges.Key))
            {
                due.Credits.Add(new AgreementBillingCredit(charges.Key, charges.First().Description, amount, today));
            }
        }
    }

    // Whether the line of a key is billed whole periods, which are never given back: neither the part a cancellation
    // leaves, nor one its renewal would bill had it not been billed already.
    private static bool IsBilledWhole(AgreementTermsTimeline timeline, string key)
        => timeline.AdditionIds.FirstOrDefault(id => key.StartsWith("line:" + id + "|", StringComparison.Ordinal)) is not { } id
            || timeline.FormsOf(id).Last().ProRata != AdditionProRata.Daily;

    private static void AddOverage(AgreementBillingDue due, Agreement agreement, AgreementBillingRecord record, DateOnly today)
    {
        foreach (var period in agreement.ClosedPeriods ?? [])
        {
            // What a closed period holds never changes: neither its amounts and rate, nor its days, which are those of its
            // StartUtc and EndUtc in the time zone the agreement had, so they aren't worked out again. One closed early,
            // by a change of terms, is billed for what was used until then. Time recorded after a period closed counts in
            // the period it is recorded in, and is billed with that one.
            if (period.IsHistory
                || period is not { Kind: EntitlementKind.Hours, Overage: > 0, OverageRate: > 0 }
                || period.End < record.BillFrom
                || record.Charges.Exists(charge => charge.Key == OveragePrefix + period.Id))
            {
                continue;
            }

            var rate = period.OverageRate.Value;
            var hours = Math.Round(period.Overage / 60m, 4, MidpointRounding.AwayFromZero);
            var amount = CurrencyScale.Round(period.Overage * rate / 60m, record.Currency);

            if (amount <= 0)
            {
                continue;
            }

            due.Items.Add(new AgreementBillingItem(
                new AgreementBillingCharge
                {
                    Key = OveragePrefix + period.Id,
                    Kind = AgreementBillingChargeKind.Overage,
                    Description = period.EntitlementName,
                    Quantity = hours,
                    Amount = amount,
                    ServiceStart = period.Start,
                    ServiceEnd = period.End,
                    DueDate = today,
                },
                null,
                null,
                CurrencyScale.Round(hours * rate, record.Currency) == amount ? rate : amount,
                "h",
                null));
        }
    }

    private static void AddMilestones(AgreementBillingDue due, Agreement agreement, AgreementBillingRecord record, DateOnly today)
    {
        var lastDay = AgreementPeriods.LastDayOf(agreement);

        foreach (var milestone in agreement.Milestones ?? [])
        {
            if (milestone.Amount <= 0
                || milestone.Status == MilestoneStatus.Billed
                || !IsDue(milestone, lastDay, today)
                || milestone.DueDate < record.BillFrom
                || record.Charges.Exists(charge => charge.Key == KeyOfMilestone(milestone.Id)))
            {
                continue;
            }

            due.Items.Add(new AgreementBillingItem(
                new AgreementBillingCharge
                {
                    Key = KeyOfMilestone(milestone.Id),
                    Kind = AgreementBillingChargeKind.Milestone,
                    Description = milestone.Name,
                    Quantity = 1,
                    Amount = CurrencyScale.Round(milestone.Amount, record.Currency),
                    DueDate = milestone.DueDate ?? today,
                },
                null,
                null,
                CurrencyScale.Round(milestone.Amount, record.Currency),
                null,
                null));
        }
    }

    /// <summary>
    /// Tells whether a milestone is due: it was marked billable, or its day came while the agreement ran.
    /// </summary>
    /// <param name="milestone">The milestone.</param>
    /// <param name="lastDay">The agreement's last day.</param>
    /// <param name="today">The day.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsDue(AgreementMilestone milestone, DateOnly? lastDay, DateOnly today)
        => milestone.Status == MilestoneStatus.Billable
            || milestone.Status == MilestoneStatus.Pending && milestone.DueDate is { } day && day <= today && !(lastDay < day);

    // Whether a renewal runs after the agreement: one canceled before it began doesn't.
    private async Task<bool> IsRenewedAsync(Agreement agreement, CancellationToken cancellationToken)
        => !string.IsNullOrEmpty(agreement.RenewedById)
            && await _agreements.FindByIdAsync(agreement.RenewedById, cancellationToken) is { } renewal
            && !(AgreementPeriods.LastDayOf(renewal) < renewal.StartDate);

    // The periods billed whole that an earlier version of the agreement billed, or that were billed in another way before
    // its billing started.
    private async Task<HashSet<string>> PeriodsOfEarlierVersionsAsync(Agreement agreement, AgreementBillingRecord record, IReadOnlyList<AgreementLinePeriod> periods, DateOnly today, CancellationToken cancellationToken)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var shared = periods.Where(period => period.IsWhole && period.Start < agreement.StartDate).ToList();

        if (shared.Count == 0 || string.IsNullOrEmpty(agreement.ParentAgreementId))
        {
            return keys;
        }

        foreach (var id in (await _versions.ListIdsAsync(agreement, cancellationToken)).Where(id => id != agreement.ItemId))
        {
            var earlier = await _records.FindByIdAsync(id, cancellationToken);

            foreach (var period in shared.Where(period => earlier?.Charges.Exists(charge => charge.Key == period.Key) == true))
            {
                keys.Add(period.Key);
            }

            if (id != agreement.ParentAgreementId || await _agreements.FindByIdAsync(id, cancellationToken) is not { } parent)
            {
                continue;
            }

            var timeline = AgreementTermsTimeline.Of(parent, await _amendments.ListAsync(id, cancellationToken), today);

            foreach (var period in AgreementBillingCalculator.PeriodsOf(parent, timeline, renewed: false, today)
                .Where(period => !period.IsArrears && period.DueDate < (earlier?.BillFrom ?? record.BillFrom)))
            {
                keys.Add(period.Key);
            }
        }

        return keys;
    }

    private string DescriptionOf(AgreementAddition addition)
        => string.IsNullOrWhiteSpace(addition.Description) ? S["Recurring service"].Value : addition.Description.Trim();
}
