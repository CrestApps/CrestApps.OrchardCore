using System.Globalization;
using CrestApps.Core;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.ExchangeRates.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker.Approvals.Models;
using CrestApps.OrchardCore.TimeTracker.Core.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Services;

/// <summary>
/// The default <see cref="ITimeEntryPostingService"/> (R11): posting runs under a lock per approval and re-reads the
/// approval inside it; every billable item has an id made from its entry, so posting again, or two postings at once,
/// make each item once; everything is saved before the lock is released and observers hear after.
/// </summary>
internal sealed class TimeEntryPostingService : ITimeEntryPostingService
{
    /// <summary>
    /// The source type of the billable items posting makes; their source id is the entry's id.
    /// </summary>
    public const string SourceType = TimeTrackerConstants.EntryRecordKind;

    /// <summary>
    /// The error of billable minutes without a customer to bill.
    /// </summary>
    public const string NoCustomer = "no-customer";

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(2);

    private readonly TimeApprovalStore _approvals;
    private readonly TimeEntryStore _entries;
    private readonly ITimeTrackerService _tracker;
    private readonly TimeStageBilling _billing;
    private readonly IRateResolver _rates;
    private readonly IEnumerable<ITimeChargeCoverageProvider> _coverage;
    private readonly IEnumerable<ITimeEntryPartyResolver> _parties;
    private readonly IEnumerable<ITimeEntryDefaultsProvider> _defaults;
    private readonly IEnumerable<ITimeEntryBillingRule> _billingRules;
    private readonly IEnumerable<ITimeEntryRateScope> _rateScopes;
    private readonly IEnumerable<ITimeApprovalObserver> _observers;
    private readonly IServiceProvider _services;
    private readonly IDistributedLock _locks;
    private readonly ISession _session;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public TimeEntryPostingService(
        TimeApprovalStore approvals,
        TimeEntryStore entries,
        ITimeTrackerService tracker,
        TimeStageBilling billing,
        IRateResolver rates,
        IEnumerable<ITimeChargeCoverageProvider> coverage,
        IEnumerable<ITimeEntryPartyResolver> parties,
        IEnumerable<ITimeEntryDefaultsProvider> defaults,
        IEnumerable<ITimeEntryBillingRule> billingRules,
        IEnumerable<ITimeEntryRateScope> rateScopes,
        IEnumerable<ITimeApprovalObserver> observers,
        IServiceProvider services,
        IDistributedLock locks,
        ISession session,
        IClock clock,
        ILogger<TimeEntryPostingService> logger,
        IStringLocalizer<TimeEntryPostingService> stringLocalizer)
    {
        _approvals = approvals;
        _entries = entries;
        _tracker = tracker;
        _billing = billing;
        _rates = rates;
        _coverage = coverage;
        _parties = parties;
        _defaults = defaults;
        _billingRules = billingRules;
        _rateScopes = rateScopes;
        _observers = observers;
        _services = services;
        _locks = locks;
        _session = session;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gives the name of the lock a period is posted under; a recall takes it too, so the period's charges are never made
    /// while they are withdrawn.
    /// </summary>
    /// <param name="approvalId">The approval.</param>
    /// <returns>The name.</returns>
    public static string LockKeyOf(string approvalId)
        => "TIMETRACKER_POST_" + approvalId;

    /// <summary>
    /// Gives the id of a billable item from its key: the same key always gives the same id.
    /// </summary>
    /// <param name="key">The key, such as <c>time:{entryId}</c>.</param>
    /// <returns>The id, 26 characters.</returns>
    public static string ItemIdOf(string key)
        => StableIds.From(key);

    public async Task<TimePostingResult> PostAsync(string approvalId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(approvalId))
        {
            return Failed(TimeApprovalErrors.NotFound, S["The time approval doesn't exist."]);
        }

        var (locker, locked) = await _locks.TryAcquireLockAsync(LockKeyOf(approvalId), _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return Failed(TimeApprovalErrors.Busy, S["The period is being posted. Try again."]);
        }

        await using (locker)
        {
            // As it is stored, not the copy read before the lock: the period may be recalled since.
            if (await _approvals.FindCommittedAsync(approvalId, cancellationToken) is not { } approval)
            {
                return Failed(TimeApprovalErrors.NotFound, S["The time approval doesn't exist."]);
            }

            if (approval.Status is not (TimeApprovalStatus.Approved or TimeApprovalStatus.Posted))
            {
                return Failed(TimeApprovalErrors.NotApproved, S["Only approved time is posted."]);
            }

            var entries = await EntriesOfAsync(approval, cancellationToken);
            var postingEntries = new List<TimePostingEntry>();
            var snapshots = new Dictionary<string, RateSnapshot>(StringComparer.Ordinal);
            var taken = new HashSet<string>(StringComparer.Ordinal);
            IReadOnlyList<string> siteCurrencies = null;

            // Rate each billable entry that is not work order labor; a snapshot already taken is kept. An entry under a
            // minute (it rounds to none), time an invoice already bills by hand, and time on a record that isn't billed
            // (such as a ticket marked no charge) are posted with nothing billed, and never stop the period.
            foreach (var entry in entries)
            {
                var minutes = MinutesOf(entry);

                if (minutes <= 0 || !string.IsNullOrEmpty(entry.BilledInvoiceId))
                {
                    continue;
                }

                var billable = await _billing.IsBillableAsync(entry.StageId, cancellationToken) && await RecordBillsAsync(entry, cancellationToken);
                var workOrder = IsWorkOrder(entry);
                decimal rate = 0;
                string currency = null;

                if (billable && !workOrder)
                {
                    if (!entry.TryGet<RateSnapshot>(out var snapshot))
                    {
                        var request = new RateRequest
                        {
                            WorkStartUtc = entry.StartUtc,
                            TimeZoneId = approval.TimeZoneId,
                            WorkRoleId = entry.WorkRoleId ?? await DefaultWorkRoleAsync(entry, cancellationToken),
                            TimeStageId = entry.StageId,
                            StageBillable = true,
                            Party = await PartyOfAsync(entry, null, cancellationToken),
                            Agreement = string.Equals(entry.ChargedTo.Kind, AgreementsConstants.RecordKind, StringComparison.Ordinal) ? entry.ChargedTo : default,
                            StaffMemberId = approval.StaffMemberId,
                        };

                        if (!request.Agreement.IsEmpty && _services.GetService<IAgreementManager>() is { } agreements && await agreements.FindByIdAsync(request.Agreement.Id, cancellationToken) is { } agreement)
                        {
                            request.PreferredCurrencies.Add(agreement.Currency);
                        }

                        foreach (var scope in _rateScopes)
                        {
                            await scope.ApplyAsync(entry, request, cancellationToken);
                        }

                        // Between default cards in several currencies, the work's own currency decides, else the site's.
                        foreach (var siteCurrency in siteCurrencies ??= await SiteCurrenciesAsync(cancellationToken))
                        {
                            request.PreferredCurrencies.Add(siteCurrency);
                        }

                        var resolution = await _rates.ResolveAsync(request, cancellationToken);

                        if (resolution.Error == RatesConstants.Errors.CurrencyRequired)
                        {
                            return await FailAsync(approval, resolution.Error, S["The time of {0} can't be priced: the rate cards are in more than one currency, and none is in the currency of the agreement, the project or the site. Add a rate card in one of those currencies, then post again.", entry.UserName ?? entry.UserId], cancellationToken);
                        }

                        if (!resolution.Succeeded)
                        {
                            return await FailAsync(approval, resolution.Error, S["No rate prices the time of {0}: {1}. Add a rate card, then post again.", entry.UserName ?? entry.UserId, resolution.Error], cancellationToken);
                        }

                        snapshot = RateSnapshot.From(resolution, request, _clock.UtcNow);

                        // On the entry now, so the cover of a money entitlement reads its rate; saved with the posting.
                        entry.Put(snapshot);
                        taken.Add(entry.ItemId);
                    }

                    snapshots[entry.ItemId] = snapshot;
                    rate = snapshot.BillRate;
                    currency = snapshot.Currency;
                }

                postingEntries.Add(new TimePostingEntry(entry.ItemId, entry.StartUtc, minutes, billable, entry.ChargedTo.IsEmpty ? null : entry.ChargedTo.ToString(), workOrder, rate, currency));
            }

            // The cover of each record the billable time is charged to.
            var covers = new Dictionary<string, TimeChargeCoverage>(StringComparer.Ordinal);

            foreach (var group in entries.Where(entry => !entry.ChargedTo.IsEmpty && snapshots.ContainsKey(entry.ItemId)).GroupBy(entry => entry.ChargedTo.ToString(), StringComparer.Ordinal))
            {
                var chargedTo = group.First().ChargedTo;
                var provider = _coverage.FirstOrDefault(candidate => string.Equals(candidate.RecordKind, chargedTo.Kind, StringComparison.OrdinalIgnoreCase));

                covers[group.Key] = provider is null
                    ? new TimeChargeCoverage { Kind = TimeCoverageKind.None }
                    : await provider.GetCoverageAsync(chargedTo, [.. group], cancellationToken) ?? new TimeChargeCoverage { Kind = TimeCoverageKind.None };
            }

            var calculation = TimeEntryPostingCalculator.Calculate(postingEntries, covers);

            if (calculation.Error is not null)
            {
                return await FailAsync(approval, calculation.Error, S["The period's time can't be posted: {0}.", calculation.Error], cancellationToken);
            }

            var billed = calculation.Items.ToDictionary(item => item.EntryId, item => item.Minutes, StringComparer.Ordinal);
            var items = _services.GetService<IBillableItemManager>();
            var posted = new List<(TimeEntry Entry, int Minutes)>();
            var parties = new Dictionary<string, (RecordRef Party, string Name)>(StringComparer.Ordinal);

            // Every billed minute needs a customer; nothing is written until each has one.
            foreach (var entry in entries.Where(entry => billed.ContainsKey(entry.ItemId)))
            {
                var cover = entry.ChargedTo.IsEmpty ? null : covers.GetValueOrDefault(entry.ChargedTo.ToString());
                var party = cover?.Party is { IsEmpty: false } coverParty ? coverParty : await PartyOfAsync(entry, null, cancellationToken);

                if (items is not null && party.IsEmpty)
                {
                    return await FailAsync(approval, NoCustomer, S["The time of {0} on {1} has billable minutes but no customer: charge it to an agreement or log it on a record with an account.", entry.UserName ?? entry.UserId, TimeApprovalDays.DayOf(entry.StartUtc, approval.TimeZoneId).ToString("d", CultureInfo.CurrentCulture)], cancellationToken);
                }

                parties[entry.ItemId] = (party, cover?.PartyName);
            }

            foreach (var entry in entries)
            {
                var minutes = billed.GetValueOrDefault(entry.ItemId);
                var posting = entry.TryGet<TimeEntryPosting>(out var saved) ? saved : new TimeEntryPosting();
                var changed = posting.BilledMinutes != minutes || entry.ApprovalState != TimeEntryApprovalState.Posted;

                snapshots.TryGetValue(entry.ItemId, out var snapshot);

                if (taken.Contains(entry.ItemId))
                {
                    changed = true;
                }

                if (items is not null)
                {
                    await BillAsync(items, approval, entry, posting, minutes, snapshot, parties.GetValueOrDefault(entry.ItemId), cancellationToken);
                }

                posting.BilledMinutes = minutes;
                entry.Put(posting);
                entry.PostedBillableItemId = posting.Items.Count > 0 ? posting.Items[0].ItemId : null;
                entry.ApprovalState = TimeEntryApprovalState.Posted;
                await _entries.UpdateAsync(entry, cancellationToken);

                if (changed)
                {
                    posted.Add((entry, minutes));
                }
            }

            var firstPosting = approval.Status != TimeApprovalStatus.Posted;

            approval.Status = TimeApprovalStatus.Posted;
            approval.PostedUtc ??= _clock.UtcNow;
            approval.PostingError = null;
            approval.ModifiedUtc = _clock.UtcNow;

            if (firstPosting)
            {
                approval.History.Add(new TimeApprovalChange { Utc = _clock.UtcNow, Action = TimeApprovalActions.Posted });
            }

            await _approvals.UpdateAsync(approval, cancellationToken);
            await _session.SaveChangesAsync(cancellationToken);

            foreach (var (entry, minutes) in posted)
            {
                await NotifyAsync(observer => observer.OnEntryPostedAsync(approval, entry, minutes, cancellationToken));
            }

            if (firstPosting)
            {
                await NotifyAsync(observer => observer.OnChangedAsync(TimeApprovalActions.Posted, approval, null, cancellationToken));
            }

            return new TimePostingResult
            {
                BilledMinutes = billed,
                BillRates = snapshots.ToDictionary(pair => pair.Key, pair => pair.Value.BillRate, StringComparer.Ordinal),
            };
        }
    }

    public async Task<string> WithdrawAsync(TimeApproval approval, IReadOnlyList<TimeEntry> entries, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(approval);
        ArgumentNullException.ThrowIfNull(entries);

        var items = _services.GetService<IBillableItemManager>();
        var found = new List<BillableItem>();

        if (items is not null)
        {
            foreach (var entry in entries)
            {
                foreach (var posted in entry.TryGet<TimeEntryPosting>(out var posting) ? posting.Items : [])
                {
                    if (await items.FindByIdAsync(posted.ItemId, cancellationToken) is { } item)
                    {
                        if (item.IsBilled)
                        {
                            return S["The period's time is on an invoice already, so it can't be recalled. Correct it by a reversal on the 'Time entries' page."];
                        }

                        found.Add(item);
                    }
                }
            }

            foreach (var item in found)
            {
                await items.DeleteAsync(item, cancellationToken);
            }
        }

        // Unapproved time is not unbilled work; the snapshots stay, they never change once taken.
        foreach (var entry in entries.Where(entry => entry.TryGet<TimeEntryPosting>(out _)))
        {
            entry.Put(new TimeEntryPosting());
            entry.PostedBillableItemId = null;
            await _entries.UpdateAsync(entry, cancellationToken);
        }

        return null;
    }

    // The currencies the site bills in: the one of new documents, else the one it reports in.
    private async Task<IReadOnlyList<string>> SiteCurrenciesAsync(CancellationToken cancellationToken)
    {
        var documents = _services.GetService<ISiteService>() is { } site ? (await site.GetSettingsAsync<InvoicingSettings>())?.DefaultCurrency : null;
        var reports = _services.GetService<IExchangeRateService>() is { } rates ? await rates.GetBaseCurrencyAsync(cancellationToken) : null;

        return [documents, reports];
    }

    // Makes, changes or withdraws the items of an entry so they bill its minutes.
    private async Task BillAsync(IBillableItemManager items, TimeApproval approval, TimeEntry entry, TimeEntryPosting posting, int minutes, RateSnapshot snapshot, (RecordRef Party, string Name) customer, CancellationToken cancellationToken)
    {
        var stored = new List<(TimePostedItem Posted, BillableItem Item)>();

        foreach (var posted in posting.Items)
        {
            stored.Add((posted, await items.FindByIdAsync(posted.ItemId, cancellationToken)));
        }

        // Withdrawn by hand since: it bills nothing any more.
        stored.RemoveAll(pair => pair.Item is null);

        var invoiced = stored.Where(pair => pair.Item.IsBilled).Sum(pair => pair.Posted.Minutes);
        var open = stored.FirstOrDefault(pair => !pair.Item.IsBilled);
        var wanted = minutes - invoiced;

        posting.CreditMinutes = wanted < 0 ? -wanted : 0;
        wanted = Math.Max(0, wanted);

        if (open.Item is not null)
        {
            if (wanted == 0)
            {
                await items.DeleteAsync(open.Item, cancellationToken);
                posting.Items.Remove(open.Posted);
            }
            else if (open.Posted.Minutes != wanted || open.Item.UnitCost != snapshot?.BillRate)
            {
                Fill(open.Item, approval, entry, wanted, snapshot);
                await items.UpdateAsync(open.Item, null, cancellationToken);
                open.Posted.Minutes = wanted;
            }

            posting.Items = [.. stored.Select(pair => pair.Posted).Where(posted => posting.Items.Contains(posted))];

            return;
        }

        posting.Items = [.. stored.Select(pair => pair.Posted)];

        if (wanted == 0 || snapshot is null || customer.Party.IsEmpty)
        {
            return;
        }

        // The first item of an entry has an id made from the entry; a later increase, once it is invoiced, its own.
        var key = posting.Items.Count == 0 ? "time:" + entry.ItemId : $"time:{entry.ItemId}:{posting.Items.Count}";
        var itemId = ItemIdOf(key);
        var item = await items.FindByIdAsync(itemId, cancellationToken);
        var isNew = item is null;

        if (isNew)
        {
            item = await items.NewAsync(cancellationToken: cancellationToken);
            item.ItemId = itemId;
        }

        item.Party = new PartyRef(customer.Party.Kind, customer.Party.Id);
        item.PartyName = customer.Name;
        Fill(item, approval, entry, wanted, snapshot);

        if (isNew)
        {
            await items.CreateAsync(item, cancellationToken);
        }
        else
        {
            await items.UpdateAsync(item, null, cancellationToken);
        }

        posting.Items.Add(new TimePostedItem { ItemId = itemId, Minutes = wanted });
    }

    private void Fill(BillableItem item, TimeApproval approval, TimeEntry entry, int minutes, RateSnapshot snapshot)
    {
        var day = TimeApprovalDays.DayOf(entry.StartUtc, approval.TimeZoneId);

        item.Kind = DocumentLineKind.Time;
        item.Date = day;
        item.Description = string.IsNullOrWhiteSpace(entry.Note)
            ? S["{0} min of {1} on {2}", minutes, entry.UserName ?? entry.UserId, day.ToString("d", CultureInfo.CurrentCulture)].Value
            : S["{0} min of {1} on {2}: {3}", minutes, entry.UserName ?? entry.UserId, day.ToString("d", CultureInfo.CurrentCulture), entry.Note].Value;

        // The quantity is exact, so the invoice line comes to the item's amount: minutes / 60 x rate, rounded once.
        item.Quantity = minutes / 60m;
        item.Unit = "h";
        item.UnitCost = snapshot?.BillRate ?? 0m;
        item.MarkupPercent = 0m;
        item.Currency = snapshot?.Currency;
        item.SourceType = SourceType;
        item.SourceId = entry.ItemId;

        // What billing review filters and groups by (plan M17): the record the time was logged on and its agreement.
        item.Subject = RecordRef.TryParse(entry.SourceRef, out var subject) ? subject : default;
        item.AgreementId = string.Equals(entry.ChargedTo.Kind, AgreementsConstants.RecordKind, StringComparison.Ordinal) ? entry.ChargedTo.Id : null;
    }

    private async Task<RecordRef> PartyOfAsync(TimeEntry entry, RecordRef? fallback, CancellationToken cancellationToken)
    {
        foreach (var resolver in _parties)
        {
            var party = await resolver.ResolveAsync(entry, cancellationToken);

            if (!party.IsEmpty)
            {
                return party;
            }
        }

        return fallback ?? default;
    }

    // Whether every billing rule lets the record the entry is logged on be billed.
    private async Task<bool> RecordBillsAsync(TimeEntry entry, CancellationToken cancellationToken)
    {
        foreach (var rule in _billingRules)
        {
            if (!await rule.IsBillableAsync(entry, cancellationToken))
            {
                return false;
            }
        }

        return true;
    }

    private async Task<string> DefaultWorkRoleAsync(TimeEntry entry, CancellationToken cancellationToken)
    {
        var probe = new TimeEntry { UserId = entry.UserId, Source = entry.Source, SourceRef = entry.SourceRef, StageId = entry.StageId };

        foreach (var provider in _defaults.OrderBy(provider => provider.Order))
        {
            if ((await provider.GetDefaultsAsync(probe, cancellationToken))?.WorkRoleId is { Length: > 0 } workRoleId)
            {
                return workRoleId;
            }
        }

        return null;
    }

    private async Task<IReadOnlyList<TimeEntry>> EntriesOfAsync(TimeApproval approval, CancellationToken cancellationToken)
        => [.. (await _tracker.ListAsync(new TimeEntryQuery { UserIds = [approval.UserId], FromUtc = approval.PeriodStartUtc, ToUtc = approval.PeriodEndUtc }, cancellationToken))
            .Where(entry => string.Equals(entry.ApprovalId, approval.ItemId, StringComparison.Ordinal) && entry.EndUtc is not null)];

    private async Task<TimePostingResult> FailAsync(TimeApproval approval, string code, string error, CancellationToken cancellationToken)
    {
        _logger.LogWarning("The time approval '{ApprovalId}' could not be posted: {Code}", approval.ItemId, code);

        // Nothing of this posting was written: the approval stays approved with the reason, and is posted again later.
        approval.PostingError = error;
        await _approvals.UpdateAsync(approval, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);

        return Failed(code, error);
    }

    private async Task NotifyAsync(Func<ITimeApprovalObserver, Task> notify)
    {
        foreach (var observer in _observers)
        {
            try
            {
                await notify(observer);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "A time approval observer failed after posting.");
            }
        }
    }

    private static TimePostingResult Failed(string code, string error)
        => new() { Code = code, Errors = [error] };

    private static int MinutesOf(TimeEntry entry)
        => entry.EndUtc is { } end ? (int)Math.Round((end - entry.StartUtc).TotalMinutes) : 0;

    // Work order labor: Work Orders bills it through its own billing (plan M13 D), so it is never posted here.
    internal static bool IsWorkOrder(TimeEntry entry)
        => string.Equals(entry.Source, TimeTrackerConstants.Sources.WorkOrder, StringComparison.Ordinal)
            || entry.SourceRef?.StartsWith(TimeTrackerConstants.Sources.WorkOrder + ":", StringComparison.Ordinal) == true;
}
