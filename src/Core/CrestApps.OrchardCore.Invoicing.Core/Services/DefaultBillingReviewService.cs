using CrestApps.OrchardCore.Invoicing.Core.Indexes;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// The default <see cref="IBillingReviewService"/>: every change runs under the billing review lock and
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
    private readonly BillingReviewInvoices _invoicing;
    private readonly IEnumerable<IBillingReviewObserver> _observers;
    private readonly IBillingPostingRuleStore _postingRules;
    private readonly IBillingPostingRuleAuthorizer _postingAuthorizer;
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
        BillingReviewInvoices invoicing,
        IEnumerable<IBillingReviewObserver> observers,
        IDistributedLock locks,
        ISession session,
        IClock clock,
        ILogger<DefaultBillingReviewService> logger,
        IStringLocalizer<DefaultBillingReviewService> stringLocalizer,
        IBillingPostingRuleStore postingRules = null,
        IBillingPostingRuleAuthorizer postingAuthorizer = null)
    {
        _items = items;
        _invoicing = invoicing;
        _observers = observers;
        _postingRules = postingRules;
        _postingAuthorizer = postingAuthorizer;
        _locks = locks;
        _session = session;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<BillingReviewPage> PageAsync(BillingReviewQuery query, int page, int pageSize, CancellationToken cancellationToken = default)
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
        => ChangeAsync(ids, BillableReviewActions.Approve, null, reviewer, Approve, cancellationToken);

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

        await using (locker)
        {
            // Read inside the lock: a posting that ran before this one finished posting its items, and they are billed.
            var candidates = await ApprovedAsync(request, cancellationToken);

            if (candidates.Count > 0)
            {
                await _invoicing.PostAsync(candidates, request.Reviewer, result, cancellationToken);
            }

            await _session.SaveChangesAsync(cancellationToken);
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

            reversed.AddRange(await _invoicing.ReverseAsync(byInvoice, reason, reviewer, result, cancellationToken));

            await _session.SaveChangesAsync(cancellationToken);
        }

        if (reversed.Count > 0)
        {
            await NotifyAsync(observer => observer.OnReviewedAsync(BillableReviewActions.Reverse, reversed, cancellationToken));
        }

        return result;
    }

    /// <inheritdoc/>
    public async Task<int> ApplyPostingRulesAsync(DateOnly today, DateOnly cutOffDate, CancellationToken cancellationToken = default)
    {
        var rules = _postingRules is null ? [] : await _postingRules.ListEnabledAsync(cancellationToken);
        var approved = 0;

        // Deferred items whose day came: back to waiting.
        var day = today.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var cutOff = cutOffDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var deferred = nameof(BillableReviewState.Deferred);
        var due = (await _session.Query<BillableItem, BillableItemReviewIndex>(index => index.ReviewState == deferred && index.DeferredUntil != null && index.DeferredUntil <= day, collection: InvoicingConstants.CollectionName)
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

            // A rule posts with the permission of whoever saved it to post: without it, it only approves.
            var posts = rule.PostImmediately && _postingAuthorizer is not null && await _postingAuthorizer.CanPostAsync(rule, cancellationToken);

            // An item after the cut-off day isn't posted yet, so it stays in the queue, where it can still be reviewed.
            if (rule.PostImmediately)
            {
                search = search.Where(index => index.Date <= cutOff);
            }

            var ids = (await search.Take(MaxPageSize).ListAsync(cancellationToken)).Select(item => item.ItemId).ToList();

            if (ids.Count > 0)
            {
                approved += (await ChangeAsync(ids, BillableReviewActions.Approve, null, null, Approve, cancellationToken, rule.ItemId)).Changed.Count;

                if (rule.PostImmediately && !posts)
                {
                    _logger.LogWarning("The billing posting rule '{RuleId}' approved items but did not post them: nobody who may post billing saved it to post.", rule.ItemId);
                }
            }

            // With what the rule approved on an earlier run that couldn't post it, such as while billing was being posted.
            if (posts && await ApprovedByRuleAsync(rule, cutOffDate, cancellationToken) is { Count: > 0 } ready)
            {
                await PostAsync(new BillingPostRequest { CutOffDate = cutOffDate, ItemIds = ready }, cancellationToken);
            }
        }

        return approved;
    }

    // The items up to the cut-off day whose approval is the rule's: nobody decided anything else about them since.
    private async Task<List<string>> ApprovedByRuleAsync(BillingPostingRule rule, DateOnly cutOffDate, CancellationToken cancellationToken)
    {
        var items = await ApprovedAsync(new BillingPostRequest { CutOffDate = cutOffDate, SourceType = rule.SourceType }, cancellationToken);

        return [.. items
            .Where(item => item.Adjustments?.LastOrDefault(adjustment => adjustment.Action != BillableReviewActions.Adjust) is { Action: BillableReviewActions.Approve, PostingRuleId: { } ruleId } && string.Equals(ruleId, rule.ItemId, StringComparison.Ordinal))
            .Select(item => item.ItemId)];
    }

    private static string Approve(BillableItem item)
    {
        item.ReviewState = BillableReviewState.Approved;
        item.DeferredUntil = null;

        return null;
    }

    private async Task<BillingReviewResult> ChangeAsync(IEnumerable<string> ids, string action, string reason, BillingReviewer reviewer, Func<BillableItem, string> change, CancellationToken cancellationToken, string postingRuleId = null)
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

                BillableItemHistory.Record(item, action, reason, reviewer, before, _clock.UtcNow, postingRuleId);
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
