using CrestApps.OrchardCore.Invoicing.Core.Indexes;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// Puts reviewed billable items on draft invoices, grouped as each customer wants them, and takes them off again. Runs under
/// the billing review lock of its caller, which saves.
/// </summary>
public sealed class BillingReviewInvoices
{
    private readonly IBillableItemManager _items;
    private readonly IInvoiceManager _invoices;
    private readonly IBillingService _billing;
    private readonly IDocumentCalculator _calculator;
    private readonly IEnumerable<IInvoiceGroupingPolicy> _policies;
    private readonly ISiteService _siteService;
    private readonly ISession _session;
    private readonly IClock _clock;
    private readonly ILogger _logger;
    private readonly IPartyBillingProfileService _profiles;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="BillingReviewInvoices"/> class.
    /// </summary>
    public BillingReviewInvoices(
        IBillableItemManager items,
        IInvoiceManager invoices,
        IBillingService billing,
        IDocumentCalculator calculator,
        IEnumerable<IInvoiceGroupingPolicy> policies,
        ISiteService siteService,
        ISession session,
        IClock clock,
        ILogger<BillingReviewInvoices> logger,
        IStringLocalizer<BillingReviewInvoices> stringLocalizer,
        IPartyBillingProfileService profiles = null)
    {
        _items = items;
        _invoices = invoices;
        _billing = billing;
        _calculator = calculator;
        _policies = policies;
        _siteService = siteService;
        _session = session;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
        _profiles = profiles;
    }

    /// <summary>
    /// Gives the source id of the draft invoice of a group: the same group always gives the same id.
    /// </summary>
    /// <param name="party">The bill-to.</param>
    /// <param name="currency">The currency.</param>
    /// <param name="policy">The grouping policy's name.</param>
    /// <param name="key">The policy's key, or <see langword="null"/>.</param>
    /// <returns>The id, 26 characters.</returns>
    public static string GroupIdOf(PartyRef party, string currency, string policy, string key)
        => StableIds.From($"{party}|{currency?.ToUpperInvariant()}|{policy}|{key}");

    /// <summary>
    /// Puts approved items on the draft invoice of their group, and makes the drafts that don't exist yet.
    /// </summary>
    /// <param name="candidates">The approved items.</param>
    /// <param name="reviewer">Who posts them, or <see langword="null"/> for the site.</param>
    /// <param name="result">Collects the invoices and what could not be posted.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    public async Task PostAsync(List<BillableItem> candidates, BillingReviewer reviewer, BillingPostResult result, CancellationToken cancellationToken = default)
    {
        var settings = await _siteService.GetSettingsAsync<InvoicingSettings>();
        var reviewSettings = await _siteService.GetSettingsAsync<BillingReviewSettings>();
        var known = new Dictionary<string, PartyBillingProfile>(StringComparer.Ordinal);
        var groups = new List<(PartyRef Party, string Currency, string Policy, string Key, PartyBillingProfile Profile, List<BillableItem> Items)>();

        foreach (var item in candidates)
        {
            var partyKey = item.Party.ToString();

            if (!known.TryGetValue(partyKey, out var profile))
            {
                known[partyKey] = profile = _profiles is null ? null : await _profiles.GetAsync(item.Party, cancellationToken);
            }

            var policyName = string.IsNullOrWhiteSpace(profile?.InvoiceGroupingPolicy) ? reviewSettings.DefaultGroupingPolicy : profile.InvoiceGroupingPolicy;
            var policy = _policies.FirstOrDefault(candidate => string.Equals(candidate.Name, policyName, StringComparison.OrdinalIgnoreCase));
            var name = policy?.Name ?? InvoicingConstants.BillingReview.CombinedPolicy;
            var key = policy?.GroupKeyOf(item);
            var currency = item.Currency?.Trim().ToUpperInvariant();
            var group = groups.FirstOrDefault(candidate => candidate.Party == item.Party && candidate.Currency == currency && candidate.Policy == name && candidate.Key == key);

            if (group.Items is null)
            {
                group = (item.Party, currency, name, key, profile, []);
                groups.Add(group);
            }

            group.Items.Add(item);
        }

        foreach (var group in groups)
        {
            var groupId = GroupIdOf(group.Party, group.Currency, group.Policy, group.Key);
            var invoice = await DraftOfAsync(groupId, cancellationToken);
            var created = invoice is null;

            if (created)
            {
                invoice = await _invoices.NewAsync(cancellationToken: cancellationToken);
                invoice.BillTo = new DocumentParty
                {
                    Party = group.Party,
                    Contact = group.Profile?.Contact,
                    ShippingAddress = group.Profile?.ShippingAddress,
                    TaxId = group.Profile?.TaxId,
                    CopyTo = [.. group.Profile?.CopyTo ?? []],
                };
                invoice.Currency = group.Currency;
                invoice.PaymentTermId = group.Profile?.PaymentTermId ?? settings.DefaultPaymentTermId;
                invoice.PricesIncludeTax = settings.PricesIncludeTax;
                invoice.AllowPartialPayment = settings.AllowPartialPayment;
                invoice.SourceType = InvoicingConstants.BillingReview.InvoiceSourceType;
                invoice.SourceId = groupId;
            }

            var ordered = group.Items
                .OrderBy(item => KindOrder(item))
                .ThenBy(item => item.Date)
                .ThenBy(item => item.CreatedUtc)
                .ThenBy(item => item.ItemId, StringComparer.Ordinal)
                .ToList();

            foreach (var item in ordered)
            {
                BillableItemHistory.Record(item, BillableReviewActions.Post, null, reviewer, BillableItemValues.Of(item), _clock.UtcNow);
            }

            var before = invoice.BilledItems.Select(billed => billed.Id).ToHashSet(StringComparer.Ordinal);
            await _billing.AddToDraftAsync(invoice, ChargesBillableSource.SourceType, ordered.Select(Candidate), cancellationToken);
            var posted = invoice.BilledItems.Select(billed => billed.Id).Where(id => !before.Contains(id)).ToList();

            foreach (var item in ordered.Where(item => !posted.Contains(item.ItemId)))
            {
                // Refused by the source (billed elsewhere since): its Post entry is not kept.
                item.Adjustments.RemoveAt(item.Adjustments.Count - 1);
                result.Errors.Add(S["{0} could not be posted.", item.Description]);
            }

            if (posted.Count == 0)
            {
                continue;
            }

            if (invoice.ServiceStart is null || ordered.Min(item => item.Date) < invoice.ServiceStart)
            {
                invoice.ServiceStart = ordered.Min(item => item.Date);
            }

            if (invoice.ServiceEnd is null || ordered.Max(item => item.Date) > invoice.ServiceEnd)
            {
                invoice.ServiceEnd = ordered.Max(item => item.Date);
            }

            await InvoiceCalculation.ApplyAsync(_calculator, invoice, settings, issueDate: null, cancellationToken);

            if (created)
            {
                await _invoices.CreateAsync(invoice, cancellationToken);
            }
            else
            {
                await _invoices.UpdateAsync(invoice, null, cancellationToken);
            }

            result.PostedItemIds.AddRange(posted);
            result.Invoices.Add(new BillingPostedInvoice
            {
                InvoiceId = invoice.ItemId,
                Party = group.Party,
                Currency = group.Currency,
                GroupingPolicy = group.Policy,
                GroupKey = group.Key,
                Created = created,
                ItemIds = posted,
            });
        }

        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation("Billing review posted {Count} items onto {Invoices} draft invoices.", result.PostedItemIds.Count, result.Invoices.Count);
        }
    }

    /// <summary>
    /// Takes items off their draft invoices. Items on an issued invoice stay: they are corrected with a credit note.
    /// </summary>
    /// <param name="byInvoice">The items, by the id of their invoice.</param>
    /// <param name="reason">Why, for the items' history.</param>
    /// <param name="reviewer">Who takes them off.</param>
    /// <param name="result">Collects the changed items and what could not be taken off.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The items taken off.</returns>
    public async Task<List<BillableItem>> ReverseAsync(IReadOnlyDictionary<string, List<BillableItem>> byInvoice, string reason, BillingReviewer reviewer, BillingReviewResult result, CancellationToken cancellationToken = default)
    {
        var reversed = new List<BillableItem>();
        var settings = await _siteService.GetSettingsAsync<InvoicingSettings>();

        foreach (var (invoiceId, items) in byInvoice)
        {
            var invoice = await _invoices.FindByIdAsync(invoiceId, cancellationToken);

            // An issued invoice locks its items: they are corrected with a credit note.
            if (invoice is not null && invoice.Status != InvoiceStatus.Draft)
            {
                result.Errors.Add(S["{0} is on an issued invoice; correct it with a credit note.", items[0].Description]);

                continue;
            }

            foreach (var item in items)
            {
                var before = BillableItemValues.Of(item);

                if (invoice is not null)
                {
                    var line = invoice.Lines.FirstOrDefault(candidate => string.Equals(candidate.Id, item.InvoiceLineId, StringComparison.Ordinal));

                    if (line is not null)
                    {
                        invoice.Lines.Remove(line);
                    }

                    var billed = invoice.BilledItems.FirstOrDefault(candidate => string.Equals(candidate.Id, item.ItemId, StringComparison.Ordinal));

                    if (billed is not null)
                    {
                        invoice.BilledItems.Remove(billed);
                    }
                }

                item.InvoiceId = null;
                item.InvoiceLineId = null;
                item.ReviewState = BillableReviewState.Approved;
                BillableItemHistory.Record(item, BillableReviewActions.Reverse, reason, reviewer, before, _clock.UtcNow);
                await _items.UpdateAsync(item, null, cancellationToken);
                reversed.Add(item);
                result.Changed.Add(item.ItemId);
            }

            if (invoice is null)
            {
                continue;
            }

            // A draft billing review made is removed once nothing is left on it.
            if (invoice.Lines.Count == 0 && string.Equals(invoice.SourceType, InvoicingConstants.BillingReview.InvoiceSourceType, StringComparison.Ordinal))
            {
                await _invoices.DeleteAsync(invoice, cancellationToken);
            }
            else
            {
                await InvoiceCalculation.ApplyAsync(_calculator, invoice, settings, issueDate: null, cancellationToken);
                await _invoices.UpdateAsync(invoice, null, cancellationToken);
            }
        }

        return reversed;
    }

    // The draft an earlier posting made for the group, while it is still a draft.
    private async Task<Invoice> DraftOfAsync(string groupId, CancellationToken cancellationToken)
    {
        var sourceType = InvoicingConstants.BillingReview.InvoiceSourceType;
        var draft = (int)InvoiceStatus.Draft;
        var found = await _session.Query<Invoice, InvoiceIndex>(index => index.SourceType == sourceType && index.SourceId == groupId && index.Status == draft, collection: InvoicingConstants.CollectionName)
            .FirstOrDefaultAsync(cancellationToken);

        return found is null ? null : await _invoices.FindByIdAsync(found.ItemId, cancellationToken);
    }

    private static BillableCandidate Candidate(BillableItem item)
        => new()
        {
            Source = ChargesBillableSource.SourceType,
            Id = item.ItemId,
            Date = item.Date,
            Kind = item.Kind,
            Description = item.Description,
            Quantity = item.Quantity,
            Unit = item.Unit,
            UnitPrice = item.UnitPrice,
            Currency = item.Currency,
            TaxCategoryCode = item.TaxCategoryCode,
        };

    // Lines are ordered recurring and fees first, then milestones and services, then time, then expenses and the rest.
    private static int KindOrder(BillableItem item)
        => item.Kind switch
        {
            DocumentLineKind.Recurring or DocumentLineKind.Fee => 0,
            DocumentLineKind.Service => 1,
            DocumentLineKind.Time or DocumentLineKind.Labor => 2,
            DocumentLineKind.Expense => 3,
            _ => 4,
        };
}
