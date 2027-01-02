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
    // An agreement this old when it is first seen was here before billing was, and isn't billed for the past.
    private const int DaysBilledBack = 31;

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
    /// Works out what the billing of an agreement starts with: how it is collected and from which day.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="parent">What was billed of the one it renews, if anything.</param>
    /// <param name="start">What was agreed, or <see langword="null"/> when it is only found by the hourly run.</param>
    /// <param name="settings">The site's settings.</param>
    /// <param name="today">The day, in the site's time zone.</param>
    /// <param name="utcNow">The time it is, in UTC.</param>
    /// <returns>Its record, which isn't saved.</returns>
    public static AgreementBillingRecord Open(Agreement agreement, AgreementBillingRecord parent, AgreementBillingStart start, AgreementBillingSettings settings, DateOnly today, DateTime utcNow)
    {
        var terms = agreement.TryGet<AgreementBillingTerms>(out var found) ? found : new AgreementBillingTerms();

        // The settings are for new agreements: one that renews another goes on as that one was collected, and by hand when it
        // was never billed here, as one that is only found does.
        // Another account than that one's isn't charged because of it, nor than the one automatically was chosen for.
        var isOtherAccount = parent is not null && start?.CollectionMode is null && parent.AccountId != agreement.AccountId;
        var isForItsAccount = IsForItsAccount(agreement, terms);
        var mode = start?.CollectionMode
            ?? (isOtherAccount ? AgreementCollectionMode.Manual : parent?.DefaultCollectionMode)
            ?? (start is null || !string.IsNullOrEmpty(agreement.ParentAgreementId) ? AgreementCollectionMode.Manual : settings.DefaultCollectionMode);
        var from = parent is not null
            ? parent.BillFrom > agreement.StartDate ? parent.BillFrom : agreement.StartDate
            : start is not null && agreement.StartDate >= today.AddDays(-DaysBilledBack) || agreement.StartDate > today ? agreement.StartDate : today;

        var collection = terms.CollectionMode switch
        {
            null => mode,
            AgreementCollectionMode.AutoPay when !(isForItsAccount ?? !isOtherAccount) => AgreementCollectionMode.Manual,
            _ => terms.CollectionMode.Value,
        };
        var isChanged = collection == AgreementCollectionMode.Manual && start?.CollectionMode is null
            && (isForItsAccount == false || isOtherAccount && (terms.CollectionMode ?? parent.DefaultCollectionMode) == AgreementCollectionMode.AutoPay);

        return new AgreementBillingRecord
        {
            ItemId = agreement.ItemId,
            AccountId = agreement.AccountId,
            Currency = AgreementBillingWork.CurrencyOf(agreement),
            DefaultCollectionMode = mode,
            CollectionMode = collection,
            AccountChangedUtc = isChanged ? utcNow : null,
            BillFrom = terms.BillFrom ?? start?.BillFrom ?? from,
            CreatedUtc = utcNow,
        };
    }

    /// <summary>
    /// Brings what the record of an agreement copied from it up to date, as long as nothing was billed.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="record">Its record.</param>
    /// <param name="start">What was chosen when its billing was started, or <see langword="null"/>.</param>
    /// <returns>Whether the record changed.</returns>
    public static bool FollowTerms(Agreement agreement, AgreementBillingRecord record, AgreementBillingStart start = null)
    {
        if (record.Charges.Count > 0)
        {
            return false;
        }

        var before = (record.Currency, record.BillFrom);
        var billFrom = agreement.TryGet<AgreementBillingTerms>(out var terms) ? terms.BillFrom : null;

        record.Currency = AgreementBillingWork.CurrencyOf(agreement);
        record.BillFrom = billFrom ?? start?.BillFrom ?? record.BillFrom;

        return before != (record.Currency, record.BillFrom);
    }

    /// <summary>
    /// Tells how an agreement is collected: as its terms say, or as the site did when its billing started. Automatically goes
    /// for the account it was chosen for: one that got another to bill is collected by hand until someone has that one
    /// charged.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="record">What was billed of it.</param>
    /// <returns>How it is collected.</returns>
    public static AgreementCollectionMode CollectionModeOf(Agreement agreement, AgreementBillingRecord record)
    {
        var isOtherAccount = !string.IsNullOrEmpty(record.AccountId) && !string.Equals(record.AccountId, agreement.AccountId, StringComparison.Ordinal);

        if (agreement.TryGet<AgreementBillingTerms>(out var terms) && terms.CollectionMode is { } mode)
        {
            return mode == AgreementCollectionMode.AutoPay && !(IsForItsAccount(agreement, terms) ?? !isOtherAccount) ? AgreementCollectionMode.Manual : mode;
        }

        return isOtherAccount ? AgreementCollectionMode.Manual : record.DefaultCollectionMode;
    }

    /// <summary>
    /// Tells whether collecting automatically was chosen for the account an agreement now has.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="terms">Its billing terms.</param>
    /// <returns>Whether it was, or <see langword="null"/> when the terms don't say for which account.</returns>
    public static bool? IsForItsAccount(Agreement agreement, AgreementBillingTerms terms)
        => string.IsNullOrEmpty(terms.CollectionAccountId) ? null : string.Equals(terms.CollectionAccountId, agreement.AccountId, StringComparison.Ordinal);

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
    /// Gives the milestone of a key.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>The milestone's id.</returns>
    public static string MilestoneOf(string key)
        => key[MilestonePrefix.Length..];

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

        var amendments = await _amendments.ListAsync(agreement.ItemId, cancellationToken);

        if (string.IsNullOrEmpty(record.Currency))
        {
            if (HasMoney(agreement))
            {
                due.Problems.Add(S["The agreement has prices and no currency, so nothing is billed. Enter its currency and save it."]);
            }

            // Hours alone need no currency: those without a rate are shown anyway.
            AddOverage(due, agreement, amendments, record, today);

            return due;
        }

        if (!string.IsNullOrEmpty(agreement.Currency) && !string.Equals(agreement.Currency, record.Currency, StringComparison.OrdinalIgnoreCase))
        {
            due.Problems.Add(S["The agreement was billed in {0} and is now in {1}, so nothing more is billed. Set the currency back, or end this agreement and start another.", record.Currency, agreement.Currency]);

            return due;
        }

        await AddLinesAsync(due, agreement, amendments, record, today, cancellationToken);
        AddOverage(due, agreement, amendments, record, today);
        AddMilestones(due, agreement, record, today);

        var purchases = (agreement.Entitlements ?? []).SelectMany(entitlement => entitlement.Purchases ?? []).Select(purchase => KeyOfTopUp(purchase.Id)).ToHashSet(StringComparer.Ordinal);

        // A top-up that failed after its price was written down added nothing, so it is only billed with its purchase.
        foreach (var charge in record.Charges.Where(charge => charge.Kind == AgreementBillingChargeKind.TopUp && charge.Amount > 0 && charge.InvoiceId is null && !charge.IsWaived && purchases.Contains(charge.Key)))
        {
            due.Items.Add(new AgreementBillingItem(charge, null, null, charge.Amount, null, null));
        }

        return due;
    }

    /// <summary>
    /// Tells whether what fell due before the first day billed is left out: the agreement ran before it was billed here, or
    /// someone chose a later day. A new agreement is billed for everything, such as a deposit due before its start.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="record">What was billed of it.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsLimited(Agreement agreement, AgreementBillingRecord record)
        => record.BillFrom > agreement.StartDate;

    /// <summary>
    /// Works out what an agreement comes to for the days before today, billed or not, by the key it is billed under: what a
    /// change makes of it tells whether days that are over cost the customer more.
    /// </summary>
    /// <param name="agreement">The agreement, with its periods closed until today.</param>
    /// <param name="record">What was billed of it.</param>
    /// <param name="today">The day, in the site's time zone.</param>
    /// <param name="unsaved">An amendment that isn't saved yet, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The least and the most of each: they differ for a milestone due today, which is no matter of the days before
    /// it. A period billed whole counts whole from its second day on, since days before today are in it.</returns>
    public async Task<IReadOnlyDictionary<string, (decimal Least, decimal Most)>> ReadPastAsync(Agreement agreement, AgreementBillingRecord record, DateOnly today, AgreementAmendment unsaved, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);
        ArgumentNullException.ThrowIfNull(record);

        var past = new Dictionary<string, (decimal Least, decimal Most)>(StringComparer.Ordinal);
        var (currency, billFrom) = (record.Currency, record.BillFrom);

        // Until something is billed, both are what the agreement says.
        if (record.Charges.Count == 0)
        {
            currency = AgreementBillingWork.CurrencyOf(agreement);
            billFrom = agreement.TryGet<AgreementBillingTerms>(out var terms) && terms.BillFrom is { } from ? from : billFrom;
        }

        if (string.IsNullOrEmpty(currency) || !string.IsNullOrEmpty(agreement.Currency) && !string.Equals(agreement.Currency, currency, StringComparison.OrdinalIgnoreCase))
        {
            return past;
        }

        var asked = new AgreementBillingRecord { ItemId = record.ItemId, AccountId = record.AccountId, Currency = currency, BillFrom = billFrom, Charges = record.Charges };
        List<AgreementAmendment> amendments = [.. await _amendments.ListAsync(agreement.ItemId, cancellationToken)];

        if (unsaved is not null)
        {
            amendments.Add(unsaved);
        }

        var billed = asked.Charges.Where(charge => charge.Kind == AgreementBillingChargeKind.RecurringLine).ToLookup(charge => charge.Key, StringComparer.Ordinal);

        foreach (var period in await PeriodsOfAsync(agreement, asked, AgreementTermsTimeline.Of(agreement, amendments, today), billed, today, today, cancellationToken))
        {
            var before = billed[period.Key].ToList();

            if (period.IsForgotten || (IsBilled(before)
                ? period.IsWhole || before.Exists(charge => charge.IsWhole)
                : IsLimited(agreement, asked) && period.DueDate < billFrom))
            {
                continue;
            }

            var quantity = string.IsNullOrEmpty(period.Terms.QuantitySource)
                ? null
                : before.Count > 0 ? before[0].Quantity : await AgreementAdditionCalculator.ReadQuantityAsync(agreement, period.Terms, today, _sources, cancellationToken);

            if (period.IsWhole && !period.IsCut)
            {
                if (period.Days[0].First < today)
                {
                    var whole = AgreementBillingCalculator.AmountOf(period, quantity, currency);

                    past[period.Key] = (whole, whole);
                }

                continue;
            }

            var days = period.Days.Where(days => days.First < today).Select(days => days.Last < today ? days : days with { Last = today.AddDays(-1) }).ToList();

            if (days.Count > 0)
            {
                var amount = AgreementBillingCalculator.AmountOf(period with { Days = days }, quantity, currency);

                past[period.Key] = (amount, amount);
            }
        }

        var due = new AgreementBillingDue();

        AddOverage(due, agreement, amendments, asked, today);

        foreach (var item in due.Items)
        {
            past[item.Charge.Key] = (item.Charge.Amount, item.Charge.Amount);
        }

        due.Items.Clear();
        AddMilestones(due, agreement, asked, today);

        foreach (var item in due.Items)
        {
            past[item.Charge.Key] = (item.Charge.DueDate < today ? item.Charge.Amount : 0, item.Charge.Amount);
        }

        return past;
    }

    /// <summary>
    /// Tells whether an agreement has anything to bill.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <returns>Whether it has.</returns>
    public static bool HasMoney(Agreement agreement)
        => agreement.Additions is { Count: > 0 }
            || agreement.Milestones is { Count: > 0 }
            || (agreement.Entitlements ?? []).Exists(entitlement => entitlement.OverageRate > 0 || entitlement.TopUp is { Price: > 0 });

    private async Task AddLinesAsync(AgreementBillingDue due, Agreement agreement, IReadOnlyList<AgreementAmendment> amendments, AgreementBillingRecord record, DateOnly today, CancellationToken cancellationToken)
    {
        // A period billed already is looked at even when it starts later than this day, so it isn't taken for one that
        // doesn't run.
        var lastBilled = record.Charges.Where(charge => charge.InvoiceId is not null && charge.ServiceStart > today).Max(charge => charge.ServiceStart) ?? today;
        var timeline = AgreementTermsTimeline.Of(agreement, amendments, today);
        var billed = record.Charges.Where(charge => charge.Kind == AgreementBillingChargeKind.RecurringLine).ToLookup(charge => charge.Key, StringComparer.Ordinal);
        var periods = await PeriodsOfAsync(agreement, record, timeline, billed, today, lastBilled, cancellationToken);

        foreach (var period in periods)
        {
            var before = billed[period.Key].ToList();
            var isNew = !IsBilled(before);

            if (isNew && period.DueDate > today || !isNew && (period.IsWhole || before.Exists(charge => charge.IsWhole)))
            {
                continue;
            }

            if (isNew && IsLimited(agreement, record) && period.DueDate < record.BillFrom)
            {
                due.Skip(DescriptionOf(period.Terms), period.DueDate, AgreementBillingSkipReason.BeforeBillFrom);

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

            // What the period comes to, what is settled for it (billed, given back or let go), and what the customer is
            // still asked for: a credit that was let go, or is only a draft, lowers the first two and not the last.
            var target = period.IsForgotten ? ShareOf(before, period, record.Currency) : AgreementBillingCalculator.AmountOf(period, quantity, record.Currency);
            var settled = before.Sum(charge => charge.Amount);
            var asked = AgreementBillingCalculator.AskedOf(before);

            // Less than was billed is credited; a line that takes off, such as a discount, is billed below zero.
            if (target < settled && settled > 0)
            {
                due.Credits.Add(new AgreementBillingCredit(period.Key, DescriptionOf(period.Terms), settled - target, today));

                continue;
            }

            // Only what exceeds what the customer is asked for already.
            var amount = asked > 0 ? Math.Max(0, target - asked) : target - asked;
            var charge = new AgreementBillingCharge
            {
                Key = period.Key,
                Kind = AgreementBillingChargeKind.RecurringLine,
                Description = DescriptionOf(period.Terms),
                Quantity = quantity ?? period.Terms.Quantity,
                Amount = amount,
                ServiceStart = period.Days[0].First,
                ServiceEnd = period.Days[^1].Last,
                IsWhole = period.IsWhole,
                DueDate = isNew ? period.DueDate : today,
            };

            // Days whose amount was let go run after all, and are paid for: from now on they count as billed.
            var letGo = -before.Where(charge => charge.IsWaived).Sum(charge => charge.Amount);

            if (Math.Min(letGo, target - settled - amount) is > 0 and var restored)
            {
                due.Nothing.Add(new AgreementBillingCharge
                {
                    Key = period.Key,
                    Kind = AgreementBillingChargeKind.RecurringLine,
                    Description = charge.Description,
                    Quantity = charge.Quantity,
                    Amount = restored,
                    DueDate = today,
                });
            }

            if (amount == 0)
            {
                if (before.Count == 0 && quantity is not null)
                {
                    due.Nothing.Add(charge);
                }

                continue;
            }

            var unitPrice = period.Terms.UnitPrice;
            var isWhole = isNew && CurrencyScale.Round(charge.Quantity * unitPrice, record.Currency) == amount;
            var note = !isNew
                ? S["Change during the period"].Value
                : period.IsWhole && !period.IsCut || period.DayCount == period.Length ? null : S["{0} of {1} days", period.DayCount, period.Length].Value;

            due.Items.Add(new AgreementBillingItem(charge, period.PlanKey, period.Terms.ProductId, isWhole ? unitPrice : amount, null, note) { Terms = period.Terms });
        }

        // A period that no longer runs at all, such as after the agreement's start was moved, was billed for nothing. One
        // billed whole is never given back: neither the part a cancellation leaves, nor one its renewal would bill had it
        // not been billed already.
        var running = periods.Select(period => period.Key).ToHashSet(StringComparer.Ordinal);

        foreach (var charges in billed.Where(charges => !running.Contains(charges.Key)))
        {
            if (charges.Sum(charge => charge.Amount) is > 0 and var amount && !charges.Any(charge => charge.IsWhole))
            {
                due.Credits.Add(new AgreementBillingCredit(charges.Key, charges.First().Description, amount, today));
            }
        }
    }

    // The periods of the recurring lines, each day of a line in one of them: a day that is billed stays with the frequency
    // and timing that billed it. What is due and not billed yet counts as billed in the order it falls due, so billing late
    // comes to the same as billing in time.
    private async Task<IReadOnlyList<AgreementLinePeriod>> PeriodsOfAsync(
        Agreement agreement,
        AgreementBillingRecord record,
        AgreementTermsTimeline timeline,
        ILookup<string, AgreementBillingCharge> billed,
        DateOnly today,
        DateOnly until,
        CancellationToken cancellationToken)
    {
        var isTakenOver = await TakenOverAsync(agreement, today, cancellationToken);
        var claims = AgreementBillingCalculator.ClaimsOf(record.Charges).ToList();
        var periods = AgreementBillingCalculator.PeriodsOf(agreement, timeline, isTakenOver, until, claims);

        if (!string.IsNullOrEmpty(agreement.ParentAgreementId) && periods.Any(period => period.Start < agreement.StartDate))
        {
            claims.InsertRange(0, await ClaimsOfEarlierVersionsAsync(agreement, record, today, cancellationToken));
            periods = AgreementBillingCalculator.PeriodsOf(agreement, timeline, isTakenOver, until, claims);
        }

        var changed = timeline.AdditionIds.Where(id => timeline.FormsOf(id).Select(AgreementBillingCalculator.PlanKeyOf).Distinct(StringComparer.Ordinal).Skip(1).Any()).ToHashSet(StringComparer.Ordinal);

        if (changed.Count == 0)
        {
            return periods;
        }

        var counted = new HashSet<string>(StringComparer.Ordinal);

        while (periods.FirstOrDefault(period => period.DueDate <= today && changed.Contains(period.AdditionId) && !IsBilled(billed[period.Key]) && !counted.Contains(period.Key)) is { } next)
        {
            counted.Add(next.Key);
            claims.Add(new AgreementLineClaim(next.AdditionId, next.PlanKey, next.Days[0].First, next.IsWhole ? next.End : next.Days[^1].Last));
            periods = AgreementBillingCalculator.PeriodsOf(agreement, timeline, isTakenOver, until, claims);
        }

        return periods;
    }

    // The days that earlier versions of the agreement billed or have yet to, or that were billed in another way before the
    // billing of the one it renews started.
    private async Task<List<AgreementLineClaim>> ClaimsOfEarlierVersionsAsync(Agreement agreement, AgreementBillingRecord record, DateOnly today, CancellationToken cancellationToken)
    {
        var claims = new List<AgreementLineClaim>();

        foreach (var id in (await _versions.ListIdsAsync(agreement, cancellationToken)).Where(id => id != agreement.ItemId))
        {
            var earlier = await _records.FindByIdAsync(id, cancellationToken);
            var isParent = id == agreement.ParentAgreementId;

            if (earlier is null && !isParent)
            {
                continue;
            }

            var version = await _agreements.FindByIdAsync(id, cancellationToken);
            var lastDay = version is null ? agreement.StartDate.AddDays(-1) : AgreementPeriods.LastDayOf(version) ?? agreement.StartDate.AddDays(-1);

            foreach (var claim in AgreementBillingCalculator.ClaimsOf(earlier?.Charges ?? []))
            {
                Add(claim, claim.Terms.ProRata != AdditionProRata.Daily);
            }

            if (version is null)
            {
                continue;
            }

            var timeline = AgreementTermsTimeline.Of(version, await _amendments.ListAsync(id, cancellationToken), today);
            var until = lastDay > today ? lastDay : today;

            if (isParent)
            {
                foreach (var period in AgreementBillingCalculator.PeriodsOf(version, timeline, isTakenOver: null, until)
                    .Where(period => !period.IsArrears && period.DueDate < (earlier?.BillFrom ?? record.BillFrom) && !(earlier?.Charges.Exists(charge => charge.Key == period.Key) == true)))
                {
                    Add(new AgreementLineClaim(period.AdditionId, null, period.Days[0].First, period.IsWhole ? period.End : period.Days[^1].Last), period.IsWhole);
                }
            }

            // Its share of a period it didn't bill yet: whichever of the two is billed first, each bills its own days.
            foreach (var period in AgreementBillingCalculator.PeriodsOf(version, timeline, await TakenOverAsync(version, today, cancellationToken), until)
                .Where(period => period.End >= agreement.StartDate && !period.IsWhole && !(earlier?.Charges.Exists(charge => charge.Key == period.Key && charge.InvoiceId is not null) == true)))
            {
                Add(new AgreementLineClaim(period.AdditionId, null, period.Days[0].First, period.Days[^1].Last), isWhole: false);
            }

            // Days past its end were given back, or never billed; a line billed whole was billed for them too.
            void Add(AgreementLineClaim claim, bool isWhole)
            {
                var last = isWhole || claim.Last <= lastDay ? claim.Last : lastDay;

                if (claim.First <= last)
                {
                    claims.Add(claim with { PlanKey = null, Last = last, Terms = null });
                }
            }
        }

        return claims;
    }

    private static bool IsBilled(IEnumerable<AgreementBillingCharge> charges)
        => charges.Any(charge => charge.InvoiceId is not null);

    // What a period comes to when only its bill still tells: its share of the days it was billed for.
    private static decimal ShareOf(List<AgreementBillingCharge> billed, AgreementLinePeriod period, string currency)
    {
        var invoiced = billed.Where(charge => charge.ServiceStart is not null).ToList();
        var days = invoiced.Max(charge => charge.ServiceEnd ?? charge.ServiceStart.Value).DayNumber - invoiced.Min(charge => charge.ServiceStart.Value).DayNumber + 1;

        return CurrencyScale.Round(invoiced.Sum(charge => charge.Amount) * Math.Min(period.DayCount, days) / days, currency);
    }

    private void AddOverage(AgreementBillingDue due, Agreement agreement, IReadOnlyList<AgreementAmendment> amendments, AgreementBillingRecord record, DateOnly today)
    {
        // What a closed period holds never changes: neither its amounts and rate, nor its days, which are those of its
        // StartUtc and EndUtc in the time zone the agreement had, so they aren't worked out again. One closed early, by a
        // change of terms, is billed for what was used until then. Time logged after a period closed counts in the first
        // period still open, also in that of a renewal, and is billed with that one only. Its id names the agreement and the
        // entitlement: agreements made from the same type share their entitlements' ids.
        // One closed without a rate is billed once a rate takes effect on its first day or before, at that rate; until then
        // it is only shown. A rate of zero is one: those hours are free.
        foreach (var period in (agreement.ClosedPeriods ?? []).Where(period => period.Kind == EntitlementKind.Hours))
        {
            AddHours(period.Id, period.EntitlementId, period.EntitlementName, period.Overage, period.OverageRate, period.Start, period.End, note: null, period.IsHistory);
        }

        // Time logged after the last period closed, which no renewal counts. Each record of it is billed once.
        foreach (var late in (agreement.LateAdjustments ?? []).Where(late => late.Kind == EntitlementKind.Hours))
        {
            AddHours(late.Id, late.EntitlementId, late.EntitlementName, late.Overage, late.OverageRate, late.PeriodStart, late.PeriodEnd, S["Logged after the period closed"].Value, isHistory: false);
        }

        void AddHours(string id, string entitlementId, string name, decimal minutes, decimal? closedRate, DateOnly start, DateOnly end, string note, bool isHistory)
        {
            var key = OveragePrefix + id;
            var hours = Math.Round(minutes / 60m, 4, MidpointRounding.AwayFromZero);

            if (minutes <= 0 || record.Charges.Exists(charge => charge.Key == key))
            {
                return;
            }

            if (IsLimited(agreement, record) && end < record.BillFrom)
            {
                due.Skip(name, end, AgreementBillingSkipReason.BeforeBillFrom, hours);

                return;
            }

            if (isHistory)
            {
                return;
            }

            if ((closedRate ?? AgreementOverageRates.RateOn(amendments, entitlementId, start, null)) is not { } rate)
            {
                due.Skip(name, end, AgreementBillingSkipReason.NoOverageRate, hours);

                return;
            }

            var amount = CurrencyScale.Round(minutes * rate / 60m, record.Currency);

            if (amount <= 0 || string.IsNullOrEmpty(record.Currency))
            {
                return;
            }

            due.Items.Add(new AgreementBillingItem(
                new AgreementBillingCharge
                {
                    Key = key,
                    Kind = AgreementBillingChargeKind.Overage,
                    Description = name,
                    Quantity = hours,
                    Amount = amount,
                    ServiceStart = start,
                    ServiceEnd = end,
                    DueDate = today,
                },
                null,
                null,
                CurrencyScale.Round(hours * rate, record.Currency) == amount ? rate : amount,
                "h",
                note));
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
                || record.Charges.Exists(charge => charge.Key == KeyOfMilestone(milestone.Id)))
            {
                continue;
            }

            // One that someone marked billable is meant to be, however early it was due.
            if (IsLimited(agreement, record) && milestone.Status != MilestoneStatus.Billable && milestone.DueDate < record.BillFrom)
            {
                due.Skip(milestone.Name, milestone.DueDate.Value, AgreementBillingSkipReason.BeforeBillFrom);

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

    // Tells which periods that go on after the agreement's end a later version of it bills whole, or null when none runs
    // after it: one that isn't active yet, or was canceled before it began, doesn't.
    private async Task<Func<string, DateOnly, DateOnly, bool>> TakenOverAsync(Agreement agreement, DateOnly today, CancellationToken cancellationToken)
    {
        const int MaxVersions = 100;

        var later = new List<(Agreement Agreement, AgreementTermsTimeline Timeline, AgreementBillingRecord Record)>();

        for (var id = agreement.RenewedById; later.Count < MaxVersions && !string.IsNullOrEmpty(id);)
        {
            if (await _agreements.FindByIdAsync(id, cancellationToken) is not { Status: not AgreementStatus.Draft and not AgreementStatus.PendingSignature } renewal
                || AgreementPeriods.LastDayOf(renewal) < renewal.StartDate)
            {
                break;
            }

            later.Add((renewal, AgreementTermsTimeline.Of(renewal, await _amendments.ListAsync(id, cancellationToken), today), await _records.FindByIdAsync(id, cancellationToken)));
            id = renewal.RenewedById;
        }

        return later.Count == 0 ? null : (additionId, start, end) => IsTaken(0, additionId, start, end);

        bool IsTaken(int index, string additionId, DateOnly start, DateOnly end)
        {
            var (version, timeline, record) = later[index];

            // What it billed whole already stays its own, whatever its terms say now.
            if (record is not null && AgreementBillingCalculator.ClaimsOf(record.Charges.Where(charge => charge.IsWhole || charge.Amount < 0))
                .Any(claim => claim.AdditionId == additionId && AgreementAdditionCalculator.PeriodOf(claim.Terms.Frequency, claim.First) == (start, end)))
            {
                return true;
            }

            if (!AgreementBillingCalculator.PeriodsOf(version, timeline, isTakenOver: null, end).Any(period => period.AdditionId == additionId && period.IsWhole && period.Start == start && period.End == end))
            {
                return false;
            }

            return !(version.EndDate < end) || index == later.Count - 1 || IsTaken(index + 1, additionId, start, end);
        }
    }

    private string DescriptionOf(AgreementAddition addition)
        => string.IsNullOrWhiteSpace(addition.Description) ? S["Recurring service"].Value : addition.Description.Trim();
}
