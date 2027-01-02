using CrestApps.Core;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.ExchangeRates.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker.Core.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Services;

/// <summary>
/// Prices the approved time of a period: whether each entry is billed, and the rate it was worked at, kept as a snapshot
/// that never changes once taken.
/// </summary>
internal sealed class TimeEntryPricer
{
    private readonly TimeStageBilling _billing;
    private readonly IRateResolver _rates;
    private readonly IEnumerable<ITimeEntryPartyResolver> _parties;
    private readonly IEnumerable<ITimeEntryDefaultsProvider> _defaults;
    private readonly IEnumerable<ITimeEntryBillingRule> _billingRules;
    private readonly IEnumerable<ITimeEntryRateScope> _rateScopes;
    private readonly IClock _clock;
    private readonly IAgreementManager _agreements;
    private readonly IExchangeRateService _exchangeRates;
    private readonly ISiteService _siteService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeEntryPricer"/> class.
    /// </summary>
    public TimeEntryPricer(
        TimeStageBilling billing,
        IRateResolver rates,
        IEnumerable<ITimeEntryPartyResolver> parties,
        IEnumerable<ITimeEntryDefaultsProvider> defaults,
        IEnumerable<ITimeEntryBillingRule> billingRules,
        IEnumerable<ITimeEntryRateScope> rateScopes,
        IClock clock,
        IStringLocalizer<TimeEntryPricer> stringLocalizer,
        IAgreementManager agreements = null,
        IExchangeRateService exchangeRates = null,
        ISiteService siteService = null)
    {
        _billing = billing;
        _rates = rates;
        _parties = parties;
        _defaults = defaults;
        _billingRules = billingRules;
        _rateScopes = rateScopes;
        _clock = clock;
        S = stringLocalizer;
        _agreements = agreements;
        _exchangeRates = exchangeRates;
        _siteService = siteService;
    }

    /// <summary>
    /// Prices the entries of a period. The snapshots it takes are put on the entries, for the caller to save.
    /// </summary>
    /// <param name="approval">The period.</param>
    /// <param name="entries">Its time.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The priced entries, or why one can't be priced.</returns>
    public async Task<TimePricing> PriceAsync(TimeApproval approval, IReadOnlyList<TimeEntry> entries, CancellationToken cancellationToken = default)
    {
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
            var workOrder = TimeEntryPostingService.IsWorkOrder(entry);
            decimal rate = 0;
            string currency = null;

            if (billable && !workOrder)
            {
                var (snapshot, isNew, code, error) = await SnapshotAsync(approval, entry, siteCurrencies ??= await SiteCurrenciesAsync(cancellationToken), cancellationToken);

                if (error is not null)
                {
                    return new TimePricing { Code = code, Error = error };
                }

                if (isNew)
                {
                    taken.Add(entry.ItemId);
                }

                snapshots[entry.ItemId] = snapshot;
                rate = snapshot.BillRate;
                currency = snapshot.Currency;
            }

            postingEntries.Add(new TimePostingEntry(entry.ItemId, entry.StartUtc, minutes, billable, entry.ChargedTo.IsEmpty ? null : entry.ChargedTo.ToString(), workOrder, rate, currency));
        }

        return new TimePricing { Entries = postingEntries, Snapshots = snapshots, Taken = taken };
    }

    /// <summary>
    /// Finds the customer an entry is billed to.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The customer, or an empty reference when no resolver knows one.</returns>
    public async Task<RecordRef> PartyOfAsync(TimeEntry entry, CancellationToken cancellationToken = default)
    {
        foreach (var resolver in _parties)
        {
            var party = await resolver.ResolveAsync(entry, cancellationToken);

            if (!party.IsEmpty)
            {
                return party;
            }
        }

        return default;
    }

    // The rate an entry was worked at: the snapshot it has, else a new one, or why no rate prices it.
    private async Task<(RateSnapshot Snapshot, bool IsNew, string Code, string Error)> SnapshotAsync(TimeApproval approval, TimeEntry entry, IReadOnlyList<string> siteCurrencies, CancellationToken cancellationToken)
    {
        if (entry.TryGet<RateSnapshot>(out var snapshot))
        {
            return (snapshot, false, null, null);
        }

        var request = new RateRequest
        {
            WorkStartUtc = entry.StartUtc,
            TimeZoneId = approval.TimeZoneId,
            WorkRoleId = entry.WorkRoleId ?? await DefaultWorkRoleAsync(entry, cancellationToken),
            TimeStageId = entry.StageId,
            StageBillable = true,
            Party = await PartyOfAsync(entry, cancellationToken),
            Agreement = string.Equals(entry.ChargedTo.Kind, AgreementsConstants.RecordKind, StringComparison.Ordinal) ? entry.ChargedTo : default,
            StaffMemberId = approval.StaffMemberId,
        };

        if (!request.Agreement.IsEmpty && _agreements is not null && await _agreements.FindByIdAsync(request.Agreement.Id, cancellationToken) is { } agreement)
        {
            request.PreferredCurrencies.Add(agreement.Currency);
        }

        foreach (var scope in _rateScopes)
        {
            await scope.ApplyAsync(entry, request, cancellationToken);
        }

        // Between default cards in several currencies, the work's own currency decides, else the site's.
        foreach (var siteCurrency in siteCurrencies)
        {
            request.PreferredCurrencies.Add(siteCurrency);
        }

        var resolution = await _rates.ResolveAsync(request, cancellationToken);

        if (resolution.Error == RatesConstants.Errors.CurrencyRequired)
        {
            return (null, false, resolution.Error, S["The time of {0} can't be priced: the rate cards are in more than one currency, and none is in the currency of the agreement, the project or the site. Add a rate card in one of those currencies, then post again.", entry.UserName ?? entry.UserId]);
        }

        if (!resolution.Succeeded)
        {
            return (null, false, resolution.Error, S["No rate prices the time of {0}: {1}. Add a rate card, then post again.", entry.UserName ?? entry.UserId, resolution.Error]);
        }

        var taken = RateSnapshot.From(resolution, request, _clock.UtcNow);

        // On the entry now, so the cover of a money entitlement reads its rate; saved with the posting.
        entry.Put(taken);

        return (taken, true, null, null);
    }

    // The currencies the site bills in: the one of new documents, else the one it reports in.
    private async Task<IReadOnlyList<string>> SiteCurrenciesAsync(CancellationToken cancellationToken)
    {
        var documents = _siteService is not null ? (await _siteService.GetSettingsAsync<InvoicingSettings>())?.DefaultCurrency : null;
        var reports = _exchangeRates is not null ? await _exchangeRates.GetBaseCurrencyAsync(cancellationToken) : null;

        return [documents, reports];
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

    private static int MinutesOf(TimeEntry entry)
        => entry.EndUtc is { } end ? (int)Math.Round((end - entry.StartUtc).TotalMinutes) : 0;
}
