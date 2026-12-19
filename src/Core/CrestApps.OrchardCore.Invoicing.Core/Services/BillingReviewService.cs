using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.Invoicing.Core.Indexes;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// The default <see cref="IBillingReviewService"/> (plan M17, R11): every change runs under the billing review lock and
/// re-reads the items inside it; posting puts each approved item on one draft invoice through the billing service,
/// which marks it billed by that invoice, so an item posted once is never posted again; everything is saved before the
/// lock is released and observers hear after.
/// </summary>
public sealed class DefaultBillingReviewService : IBillingReviewService
{
    /// <summary>
    /// The name of the lock every billing review change takes.
    /// </summary>
    public const string LockName = "INVOICING_BILLING_REVIEW";

    private const int MaxPageSize = 200;

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(5);

    private readonly IBillableItemManager _items;
    private readonly IInvoiceManager _invoices;
    private readonly IBillingService _billing;
    private readonly IDocumentCalculator _calculator;
    private readonly IEnumerable<IInvoiceGroupingPolicy> _policies;
    private readonly IEnumerable<IBillingReviewObserver> _observers;
    private readonly IServiceProvider _serviceProvider;
    private readonly ISiteService _siteService;
    private readonly IDistributedLock _locks;
    private readonly ISession _session;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultBillingReviewService"/> class.
    /// </summary>
    public DefaultBillingReviewService(
        IBillableItemManager items,
        IInvoiceManager invoices,
        IBillingService billing,
        IDocumentCalculator calculator,
        IEnumerable<IInvoiceGroupingPolicy> policies,
        IEnumerable<IBillingReviewObserver> observers,
        IServiceProvider serviceProvider,
        ISiteService siteService,
        IDistributedLock locks,
        ISession session,
        IClock clock,
        ILogger<DefaultBillingReviewService> logger,
        IStringLocalizer<DefaultBillingReviewService> stringLocalizer)
    {
        _items = items;
        _invoices = invoices;
        _billing = billing;
        _calculator = calculator;
        _policies = policies;
        _observers = observers;
        _serviceProvider = serviceProvider;
        _siteService = siteService;
        _locks = locks;
        _session = session;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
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
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{party}|{currency?.ToUpperInvariant()}|{policy}|{key}"));
        const string alphabet = "0123456789abcdefghjkmnpqrstvwxyz";
        var id = new StringBuilder(26);

        for (var index = 0; index < 26; index++)
        {
            id.Append(alphabet[hash[index] % 32]);
        }

        return id.ToString();
    }

    /// <inheritdoc/>
    public async Task<BillingReviewPage> ListAsync(BillingReviewQuery query, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        query ??= new BillingReviewQuery();
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var search = Filter(_session.Query<BillableItem, BillableItemReviewIndex>(collection: InvoicingConstants.CollectionName), query);
        var count = await search.CountAsync(cancellationToken);
        var items = await search
            .OrderBy(index => index.Date)
            .ThenBy(index => index.CreatedUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ListAsync(cancellationToken);

        return new BillingReviewPage { Items = [.. items], Count = count };
    }

    /// <inheritdoc/>
    public Task<BillingReviewResult> ApproveAsync(IEnumerable<string> ids, BillingReviewer reviewer, CancellationToken cancellationToken = default)
        => ChangeAsync(ids, BillableReviewActions.Approve, null, reviewer, item =>
        {
            item.ReviewState = BillableReviewState.Approved;
            item.DeferredUntil = null;

            return null;
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<BillingReviewResult> AdjustAsync(string id, BillableItemChange change, BillingReviewer reviewer, CancellationToken cancellationToken = default)
    {
        if (change is null || string.IsNullOrWhiteSpace(change.Reason))
        {
            var refused = new BillingReviewResult();
            refused.Errors.Add(S["Say why the item is adjusted."]);

            return Task.FromResult(refused);
        }

        return ChangeAsync([id], BillableReviewActions.Adjust, change.Reason, reviewer, item =>
        {
            if (change.Quantity is { } quantity)
            {
                if (quantity <= 0m)
                {
                    return S["The quantity must be above zero."];
                }

                item.Quantity = quantity;
            }

            if (change.UnitPrice is { } price)
            {
                if (price < 0m)
                {
                    return S["The price can't be negative."];
                }

                if (price != item.UnitPrice)
                {
                    item.PriceOverride = Math.Round(price, 4, MidpointRounding.AwayFromZero);
                }
            }

            if (!string.IsNullOrWhiteSpace(change.Description))
            {
                item.Description = change.Description.Trim();
            }

            return null;
        }, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<BillingReviewResult> MarkNonBillableAsync(IEnumerable<string> ids, string reason, BillingReviewer reviewer, CancellationToken cancellationToken = default)
        => ChangeAsync(ids, BillableReviewActions.NonBillable, reason, reviewer, item =>
        {
            item.ReviewState = BillableReviewState.NonBillable;
            item.DeferredUntil = null;

            return null;
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<BillingReviewResult> DeferAsync(IEnumerable<string> ids, DateOnly? until, string reason, BillingReviewer reviewer, CancellationToken cancellationToken = default)
        => ChangeAsync(ids, BillableReviewActions.Defer, reason, reviewer, item =>
        {
            item.ReviewState = BillableReviewState.Deferred;
            item.DeferredUntil = until;

            return null;
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<BillingReviewResult> ReopenAsync(IEnumerable<string> ids, BillingReviewer reviewer, CancellationToken cancellationToken = default)
        => ChangeAsync(ids, BillableReviewActions.Reopen, null, reviewer, item =>
        {
            item.ReviewState = BillableReviewState.Pending;
            item.DeferredUntil = null;

            return null;
        }, cancellationToken);

    /// <inheritdoc/>
    public async Task<BillingPostResult> PostAsync(BillingPostRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var result = new BillingPostResult();
        var (locker, locked) = await _locks.TryAcquireLockAsync(LockName, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            result.Code = BillingPostResult.Busy;
            result.Errors.Add(S["Billing is being posted. Try again."]);

            return result;
        }

        List<BillableItem> superseded;

        await using (locker)
        {
            // Read inside the lock: a posting that ran before this one finished posting its items, and they are billed.
            var candidates = await ApprovedAsync(request, cancellationToken);

            superseded = await SupersedeAsync(candidates, cancellationToken);
            result.SupersededItemIds.AddRange(superseded.Select(item => item.ItemId));
            candidates.RemoveAll(item => superseded.Contains(item));

            if (candidates.Count > 0)
            {
                await PostGroupsAsync(candidates, request.Reviewer, result, cancellationToken);
            }

            await _session.SaveChangesAsync(cancellationToken);
        }

        if (superseded.Count > 0)
        {
            await NotifyAsync(observer => observer.OnReviewedAsync(BillableReviewActions.NonBillable, superseded, cancellationToken));
        }

        if (result.PostedItemIds.Count > 0)
        {
            await NotifyAsync(observer => observer.OnPostedAsync(result, cancellationToken));
        }

        return result;
    }

    /// <inheritdoc/>
    public async Task<BillingReviewResult> ReverseAsync(IEnumerable<string> ids, string reason, BillingReviewer reviewer, CancellationToken cancellationToken = default)
    {
        var result = new BillingReviewResult();
        var wanted = (ids ?? []).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToList();
        var (locker, locked) = await _locks.TryAcquireLockAsync(LockName, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            result.Errors.Add(S["Billing is being posted. Try again."]);

            return result;
        }

        var reversed = new List<BillableItem>();

        await using (locker)
        {
            var byInvoice = new Dictionary<string, List<BillableItem>>(StringComparer.Ordinal);

            foreach (var id in wanted)
            {
                if (await _items.FindByIdAsync(id, cancellationToken) is not { } item)
                {
                    result.Errors.Add(S["The billable item {0} no longer exists.", id]);

                    continue;
                }

                if (!item.IsBilled)
                {
                    result.Errors.Add(S["{0} is not on an invoice.", item.Description]);

                    continue;
                }

                if (!byInvoice.TryGetValue(item.InvoiceId, out var list))
                {
                    byInvoice[item.InvoiceId] = list = [];
                }

                list.Add(item);
            }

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
                    Record(item, BillableReviewActions.Reverse, reason, reviewer, before);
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

            await _session.SaveChangesAsync(cancellationToken);
        }

        if (reversed.Count > 0)
        {
            await NotifyAsync(observer => observer.OnReviewedAsync(BillableReviewActions.Reverse, reversed, cancellationToken));
        }

        return result;
    }

    /// <inheritdoc/>
    public async Task<int> ApplyPostingRulesAsync(DateOnly cutOffDate, CancellationToken cancellationToken = default)
    {
        var store = _serviceProvider.GetService<IBillingPostingRuleStore>();
        var rules = store is null ? [] : await store.ListEnabledAsync(cancellationToken);
        var approved = 0;

        // Deferred items whose day came: back to waiting.
        var today = cutOffDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var deferred = nameof(BillableReviewState.Deferred);
        var due = (await _session.Query<BillableItem, BillableItemReviewIndex>(index => index.ReviewState == deferred && index.DeferredUntil != null && index.DeferredUntil <= today, collection: InvoicingConstants.CollectionName)
            .Take(MaxPageSize)
            .ListAsync(cancellationToken)).ToList();

        if (due.Count > 0)
        {
            await ReopenAsync(due.Select(item => item.ItemId), null, cancellationToken);
        }

        foreach (var rule in rules)
        {
            var source = rule.SourceType;
            var pending = nameof(BillableReviewState.Pending);
            var search = _session.Query<BillableItem, BillableItemReviewIndex>(index => index.ReviewState == pending, collection: InvoicingConstants.CollectionName);

            search = string.Equals(source, BillingReviewQuery.ManualSource, StringComparison.Ordinal)
                ? search.Where(index => index.SourceType == null)
                : search.Where(index => index.SourceType == source);

            if (rule.MaximumAmount is { } maximum)
            {
                search = search.Where(index => index.Amount <= maximum);
            }

            var ids = (await search.Take(MaxPageSize).ListAsync(cancellationToken)).Select(item => item.ItemId).ToList();

            if (ids.Count == 0)
            {
                continue;
            }

            var outcome = await ApproveAsync(ids, null, cancellationToken);
            approved += outcome.Changed.Count;

            if (rule.PostImmediately && outcome.Changed.Count > 0)
            {
                // A rule posts with the permission of whoever saved it to post: without it, it only approves.
                if (_serviceProvider.GetService<IBillingPostingRuleAuthorizer>() is { } authorizer && await authorizer.CanPostAsync(rule, cancellationToken))
                {
                    await PostAsync(new BillingPostRequest { CutOffDate = cutOffDate, ItemIds = outcome.Changed }, cancellationToken);
                }
                else
                {
                    _logger.LogWarning("The billing posting rule '{RuleId}' approved items but did not post them: nobody who may post billing saved it to post.", rule.ItemId);
                }
            }
        }

        return approved;
    }

    private async Task<BillingReviewResult> ChangeAsync(IEnumerable<string> ids, string action, string reason, BillingReviewer reviewer, Func<BillableItem, string> change, CancellationToken cancellationToken)
    {
        var result = new BillingReviewResult();
        var wanted = (ids ?? []).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToList();

        if (wanted.Count == 0)
        {
            return result;
        }

        var (locker, locked) = await _locks.TryAcquireLockAsync(LockName, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            result.Errors.Add(S["Billing is being posted. Try again."]);

            return result;
        }

        var changed = new List<BillableItem>();

        await using (locker)
        {
            foreach (var id in wanted)
            {
                if (await _items.FindByIdAsync(id, cancellationToken) is not { } item)
                {
                    result.Errors.Add(S["The billable item {0} no longer exists.", id]);

                    continue;
                }

                if (item.IsBilled)
                {
                    result.Errors.Add(S["{0} is on an invoice already: reverse it first.", item.Description]);

                    continue;
                }

                var before = BillableItemValues.Of(item);
                var error = change(item);

                if (error is not null)
                {
                    result.Errors.Add(error);

                    continue;
                }

                Record(item, action, reason, reviewer, before);
                await _items.UpdateAsync(item, null, cancellationToken);
                changed.Add(item);
                result.Changed.Add(item.ItemId);
            }

            await _session.SaveChangesAsync(cancellationToken);
        }

        if (changed.Count > 0)
        {
            await NotifyAsync(observer => observer.OnReviewedAsync(action, changed, cancellationToken));
        }

        return result;
    }

    private void Record(BillableItem item, string action, string reason, BillingReviewer reviewer, BillableItemValues before)
    {
        item.Adjustments ??= [];
        item.Adjustments.Add(new BillableItemAdjustment
        {
            Action = action,
            Utc = _clock.UtcNow,
            UserId = reviewer?.UserId,
            UserName = reviewer?.UserName,
            Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            Before = before,
            After = BillableItemValues.Of(item),
        });
    }

    // The approved items not on an invoice, dated on or before the cut-off day, that the request names.
    private async Task<List<BillableItem>> ApprovedAsync(BillingPostRequest request, CancellationToken cancellationToken)
    {
        var approved = nameof(BillableReviewState.Approved);
        var cutOff = request.CutOffDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var search = _session.Query<BillableItem, BillableItemReviewIndex>(index => index.ReviewState == approved && !index.IsBilled && index.Date <= cutOff, collection: InvoicingConstants.CollectionName);

        if (request.ItemIds is { Count: > 0 } wanted)
        {
            var ids = wanted.ToArray();
            search = search.Where(index => index.ItemId.IsIn(ids));
        }

        if (!request.Party.IsEmpty)
        {
            var kind = request.Party.Kind;
            var partyId = request.Party.Id;
            search = search.Where(index => index.PartyKind == kind && index.PartyId == partyId);
        }

        if (!string.IsNullOrEmpty(request.SourceType))
        {
            var source = request.SourceType;
            search = string.Equals(source, BillingReviewQuery.ManualSource, StringComparison.Ordinal)
                ? search.Where(index => index.SourceType == null)
                : search.Where(index => index.SourceType == source);
        }

        return [.. (await search.OrderBy(index => index.Date).ThenBy(index => index.CreatedUtc).ListAsync(cancellationToken))
            .Where(item => item.ReviewState == BillableReviewState.Approved && !item.IsBilled && !item.Party.IsEmpty)];
    }

    // One hour is billed once (plan M17): an agreement's total for a period (its overage) and the entries time posting
    // billed one by one for the same agreement and period bill the same time. Billing review decides here, the only place
    // items are posted: the entries win while neither is on an invoice; once one side is on an invoice, the other is
    // taken off the bill.
    private async Task<List<BillableItem>> SupersedeAsync(List<BillableItem> candidates, CancellationToken cancellationToken)
    {
        var superseded = new List<BillableItem>();
        var time = nameof(DocumentLineKind.Time);
        var nonBillable = nameof(BillableReviewState.NonBillable);

        foreach (var agreementId in candidates.Where(item => item.Kind == DocumentLineKind.Time && !string.IsNullOrEmpty(item.AgreementId)).Select(item => item.AgreementId).Distinct(StringComparer.Ordinal))
        {
            var id = agreementId;
            var all = (await _session.Query<BillableItem, BillableItemReviewIndex>(index => index.AgreementId == id && index.Kind == time && index.ReviewState != nonBillable, collection: InvoicingConstants.CollectionName)
                .ListAsync(cancellationToken)).ToList();
            var totals = all.Where(item => item.PeriodStart is not null && item.PeriodEnd is not null).ToList();

            foreach (var total in totals)
            {
                var entries = all.Where(item => item.PeriodStart is null && item.Date >= total.PeriodStart && item.Date <= total.PeriodEnd).ToList();

                if (entries.Count == 0)
                {
                    continue;
                }

                if (total.IsBilled)
                {
                    foreach (var entry in entries.Where(entry => !entry.IsBilled))
                    {
                        await SupersedeAsync(entry, S["The agreement's overage for {0:d} to {1:d} bills this time.", total.PeriodStart, total.PeriodEnd], superseded, cancellationToken);
                    }
                }
                else
                {
                    await SupersedeAsync(total, S["The time of the period is billed by its entries."], superseded, cancellationToken);
                }
            }
        }

        return superseded;
    }

    private async Task SupersedeAsync(BillableItem item, string reason, List<BillableItem> superseded, CancellationToken cancellationToken)
    {
        if (superseded.Contains(item))
        {
            return;
        }

        var before = BillableItemValues.Of(item);

        item.ReviewState = BillableReviewState.NonBillable;
        Record(item, BillableReviewActions.NonBillable, reason, null, before);
        await _items.UpdateAsync(item, null, cancellationToken);
        superseded.Add(item);
    }

    private async Task PostGroupsAsync(List<BillableItem> candidates, BillingReviewer reviewer, BillingPostResult result, CancellationToken cancellationToken)
    {
        var settings = await _siteService.GetSettingsAsync<InvoicingSettings>();
        var reviewSettings = await _siteService.GetSettingsAsync<BillingReviewSettings>();
        var profiles = _serviceProvider.GetService<IPartyBillingProfileService>();
        var known = new Dictionary<string, PartyBillingProfile>(StringComparer.Ordinal);
        var groups = new List<(PartyRef Party, string Currency, string Policy, string Key, PartyBillingProfile Profile, List<BillableItem> Items)>();

        foreach (var item in candidates)
        {
            var partyKey = item.Party.ToString();

            if (!known.TryGetValue(partyKey, out var profile))
            {
                known[partyKey] = profile = profiles is null ? null : await profiles.GetAsync(item.Party, cancellationToken);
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
                Record(item, BillableReviewActions.Post, null, reviewer, BillableItemValues.Of(item));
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

            if (invoice.ServiceStart is null || ordered.Min(item => item.PeriodStart ?? item.Date) < invoice.ServiceStart)
            {
                invoice.ServiceStart = ordered.Min(item => item.PeriodStart ?? item.Date);
            }

            if (invoice.ServiceEnd is null || ordered.Max(item => item.PeriodEnd ?? item.Date) > invoice.ServiceEnd)
            {
                invoice.ServiceEnd = ordered.Max(item => item.PeriodEnd ?? item.Date);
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

    private static IQuery<BillableItem, BillableItemReviewIndex> Filter(IQuery<BillableItem, BillableItemReviewIndex> search, BillingReviewQuery query)
    {
        if (query.AccountIds is { } accountIds)
        {
            var accounts = accountIds.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray();
            var account = PartyKinds.Account;
            search = search.Where(index => index.PartyKind == account && index.PartyId.IsIn(accounts));
        }

        if (!query.Party.IsEmpty)
        {
            var kind = query.Party.Kind;
            var partyId = query.Party.Id;
            search = search.Where(index => index.PartyKind == kind && index.PartyId == partyId);
        }

        if (!string.IsNullOrEmpty(query.AgreementId))
        {
            var agreementId = query.AgreementId;
            search = search.Where(index => index.AgreementId == agreementId);
        }

        if (!string.IsNullOrEmpty(query.ProjectId))
        {
            var projectId = query.ProjectId;
            search = search.Where(index => index.ProjectId == projectId);
        }

        if (!string.IsNullOrEmpty(query.SourceType))
        {
            var source = query.SourceType;
            search = string.Equals(source, BillingReviewQuery.ManualSource, StringComparison.Ordinal)
                ? search.Where(index => index.SourceType == null)
                : search.Where(index => index.SourceType == source);
        }

        if (query.From is { } from)
        {
            var first = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            search = search.Where(index => index.Date >= first);
        }

        if (query.Through is { } through)
        {
            var last = through.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            search = search.Where(index => index.Date <= last);
        }

        if (query.States is { Count: > 0 } states)
        {
            var names = states.Select(state => state.ToString()).ToArray();
            search = search.Where(index => index.ReviewState.IsIn(names));
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var text = query.Search.Trim();
            search = search.Where(index => index.PartyName.Contains(text));
        }

        return search;
    }

    private async Task NotifyAsync(Func<IBillingReviewObserver, Task> notify)
    {
        foreach (var observer in _observers)
        {
            try
            {
                await notify(observer);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "A billing review observer failed.");
            }
        }
    }
}

/// <summary>
/// The built-in <c>Combined</c> grouping policy: all of a customer's items in a currency on one invoice.
/// </summary>
public sealed class CombinedInvoiceGroupingPolicy : IInvoiceGroupingPolicy
{
    /// <inheritdoc/>
    public string Name => InvoicingConstants.BillingReview.CombinedPolicy;

    /// <inheritdoc/>
    public string GroupKeyOf(BillableItem item)
        => null;
}

/// <summary>
/// The built-in <c>Subject</c> grouping policy: the items of each subject, such as a ticket or a work order, on an
/// invoice of their own.
/// </summary>
public sealed class SubjectInvoiceGroupingPolicy : IInvoiceGroupingPolicy
{
    /// <inheritdoc/>
    public string Name => InvoicingConstants.BillingReview.SubjectPolicy;

    /// <inheritdoc/>
    public string GroupKeyOf(BillableItem item)
        => item is null || item.Subject.IsEmpty ? null : item.Subject.ToString();
}
