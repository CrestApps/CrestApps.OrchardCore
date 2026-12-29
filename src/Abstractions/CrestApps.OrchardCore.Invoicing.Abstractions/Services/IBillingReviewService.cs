using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// The one place finance reviews billable work and turns it into invoices: it lists the billable items of
/// every source, approves, adjusts (with a reason, before and after kept), marks non-billable or defers them, posts the
/// approved ones up to a cut-off day onto draft invoices grouped by bill-to, currency and the bill-to's
/// <see cref="IInvoiceGroupingPolicy"/>, and reverses a posted item before its invoice is issued. Posting is done once
/// per item, under a lock, however often and however many times at once it is asked for.
/// </summary>
public interface IBillingReviewService
{
    /// <summary>
    /// Lists a page of the billable items a query matches, oldest first.
    /// </summary>
    /// <param name="query">What to list.</param>
    /// <param name="page">The page, from 1.</param>
    /// <param name="pageSize">The items on a page, at most 200.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The page and how many items match in all.</returns>
    Task<BillingReviewPage> ListAsync(BillingReviewQuery query, int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>
    /// Approves items for the next posting.
    /// </summary>
    /// <param name="ids">The items.</param>
    /// <param name="reviewer">Who approves, or <see langword="null"/> for a rule.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What changed, and why an item could not be approved.</returns>
    Task<BillingReviewResult> ApproveAsync(IEnumerable<string> ids, BillingReviewer reviewer, CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes an item's quantity, price or description, with the reason; the item before and after are kept on it.
    /// </summary>
    /// <param name="id">The item.</param>
    /// <param name="change">The change and its reason.</param>
    /// <param name="reviewer">Who changes it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What changed, or why it could not.</returns>
    Task<BillingReviewResult> AdjustAsync(string id, BillableItemChange change, BillingReviewer reviewer, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes items off the bill.
    /// </summary>
    /// <param name="ids">The items.</param>
    /// <param name="reason">Why.</param>
    /// <param name="reviewer">Who, or <see langword="null"/> for a rule.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What changed.</returns>
    Task<BillingReviewResult> MarkNonBillableAsync(IEnumerable<string> ids, string reason, BillingReviewer reviewer, CancellationToken cancellationToken = default);

    /// <summary>
    /// Leaves items for a later bill.
    /// </summary>
    /// <param name="ids">The items.</param>
    /// <param name="until">The day they come back to the queue, or <see langword="null"/> to keep them until reopened.</param>
    /// <param name="reason">Why.</param>
    /// <param name="reviewer">Who.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What changed.</returns>
    Task<BillingReviewResult> DeferAsync(IEnumerable<string> ids, DateOnly? until, string reason, BillingReviewer reviewer, CancellationToken cancellationToken = default);

    /// <summary>
    /// Puts approved, non-billable or deferred items back to waiting for review.
    /// </summary>
    /// <param name="ids">The items.</param>
    /// <param name="reviewer">Who.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What changed.</returns>
    Task<BillingReviewResult> ReopenAsync(IEnumerable<string> ids, BillingReviewer reviewer, CancellationToken cancellationToken = default);

    /// <summary>
    /// Posts the approved items dated on or before the cut-off day onto draft invoices: one draft per bill-to, currency
    /// and grouping key, appended to the draft an earlier posting made for the same group while it is still a draft.
    /// An item is posted once: a posting that runs at the same time waits, then finds it posted.
    /// </summary>
    /// <param name="request">What to post.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The drafts made or added to, and the items posted.</returns>
    Task<BillingPostResult> PostAsync(BillingPostRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes posted items off their draft invoice, back to approved; an item on an issued invoice can't be reversed.
    /// </summary>
    /// <param name="ids">The items.</param>
    /// <param name="reason">Why.</param>
    /// <param name="reviewer">Who.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What changed, and why an item could not be reversed.</returns>
    Task<BillingReviewResult> ReverseAsync(IEnumerable<string> ids, string reason, BillingReviewer reviewer, CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs the enabled posting rules: approves the waiting items of each rule's source (within its amount) and returns
    /// deferred items whose day came back to the queue. A rule that posts at once approves the items up to the cut-off day,
    /// so later ones can still be reviewed, and posts them with any it approved earlier that weren't posted.
    /// </summary>
    /// <param name="today">The day it is, which brings back the items deferred until then.</param>
    /// <param name="cutOffDate">The cut-off day of the postings the rules make.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many items the rules approved.</returns>
    Task<int> ApplyPostingRulesAsync(DateOnly today, DateOnly cutOffDate, CancellationToken cancellationToken = default);
}

/// <summary>
/// Who acts in billing review.
/// </summary>
/// <param name="UserId">The user's id.</param>
/// <param name="UserName">The user's name, kept on the items' history.</param>
public sealed record BillingReviewer(string UserId, string UserName);

/// <summary>
/// What a reviewer changes on a billable item.
/// </summary>
public sealed class BillableItemChange
{
    /// <summary>
    /// Gets or sets the new quantity, or <see langword="null"/> to keep it.
    /// </summary>
    public decimal? Quantity { get; set; }

    /// <summary>
    /// Gets or sets the new price of each, or <see langword="null"/> to keep it. Changing it needs the Adjust billable
    /// rates permission, checked by the caller.
    /// </summary>
    public decimal? UnitPrice { get; set; }

    /// <summary>
    /// Gets or sets the new description, or <see langword="null"/> to keep it.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets why; required.
    /// </summary>
    public string Reason { get; set; }
}

/// <summary>
/// What the billing review queue lists.
/// </summary>
public sealed class BillingReviewQuery
{
    /// <summary>
    /// Gets or sets the customer, or an empty reference for every customer.
    /// </summary>
    public PartyRef Party { get; set; }

    /// <summary>
    /// Gets or sets the agreement, or <see langword="null"/>.
    /// </summary>
    public string AgreementId { get; set; }

    /// <summary>
    /// Gets or sets the project, or <see langword="null"/>.
    /// </summary>
    public string ProjectId { get; set; }

    /// <summary>
    /// Gets or sets the source type, such as <c>TimeEntry</c> or <c>Expense</c>; <see cref="ManualSource"/> for the
    /// charges entered by hand; <see langword="null"/> for every source.
    /// </summary>
    public string SourceType { get; set; }

    /// <summary>
    /// Gets or sets the first day, or <see langword="null"/>.
    /// </summary>
    public DateOnly? From { get; set; }

    /// <summary>
    /// Gets or sets the last day, or <see langword="null"/>.
    /// </summary>
    public DateOnly? Through { get; set; }

    /// <summary>
    /// Gets or sets the states to list; empty for every state.
    /// </summary>
    public IReadOnlyCollection<BillableReviewState> States { get; set; } = [];

    /// <summary>
    /// Gets or sets text the customer's name must contain, or <see langword="null"/>.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the only accounts whose items to list, for someone who reviews the billing of the accounts they look
    /// after; <see langword="null"/> for every customer.
    /// </summary>
    public IReadOnlyCollection<string> AccountIds { get; set; }

    /// <summary>
    /// The source type that stands for the charges staff entered by hand, which have none.
    /// </summary>
    public const string ManualSource = "Manual";
}

/// <summary>
/// A page of the billing review queue.
/// </summary>
public sealed class BillingReviewPage
{
    /// <summary>
    /// Gets or sets the items on the page.
    /// </summary>
    public IReadOnlyList<BillableItem> Items { get; set; } = [];

    /// <summary>
    /// Gets or sets how many items match in all.
    /// </summary>
    public int Count { get; set; }
}

/// <summary>
/// What a billing review action did.
/// </summary>
public sealed class BillingReviewResult
{
    /// <summary>
    /// Gets the ids of the items it changed.
    /// </summary>
    public List<string> Changed { get; } = [];

    /// <summary>
    /// Gets why items could not be changed.
    /// </summary>
    public List<string> Errors { get; } = [];

    /// <summary>
    /// Gets whether nothing failed.
    /// </summary>
    public bool Succeeded => Errors.Count == 0;
}

/// <summary>
/// What to post.
/// </summary>
public sealed class BillingPostRequest
{
    /// <summary>
    /// Gets or sets the cut-off day: approved items dated on or before it are posted, later ones wait.
    /// </summary>
    public DateOnly CutOffDate { get; set; }

    /// <summary>
    /// Gets or sets the items to post, or empty to post every approved item up to the cut-off day.
    /// </summary>
    public IReadOnlyCollection<string> ItemIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the only customer to post, or an empty reference for every customer.
    /// </summary>
    public PartyRef Party { get; set; }

    /// <summary>
    /// Gets or sets the only source type to post, or <see langword="null"/> for every source.
    /// </summary>
    public string SourceType { get; set; }

    /// <summary>
    /// Gets or sets who posts, or <see langword="null"/> for a rule.
    /// </summary>
    public BillingReviewer Reviewer { get; set; }
}

/// <summary>
/// What a posting did.
/// </summary>
public sealed class BillingPostResult
{
    /// <summary>
    /// The code of a posting refused because another one is running and didn't finish in time.
    /// </summary>
    public const string Busy = "busy";

    /// <summary>
    /// Gets or sets why it was refused, or <see langword="null"/>.
    /// </summary>
    public string Code { get; set; }

    /// <summary>
    /// Gets the draft invoices it made or added to.
    /// </summary>
    public List<BillingPostedInvoice> Invoices { get; } = [];

    /// <summary>
    /// Gets the items it posted.
    /// </summary>
    public List<string> PostedItemIds { get; } = [];

    /// <summary>
    /// Gets why items could not be posted.
    /// </summary>
    public List<string> Errors { get; } = [];

    /// <summary>
    /// Gets whether nothing failed.
    /// </summary>
    public bool Succeeded => Code is null && Errors.Count == 0;
}

/// <summary>
/// A draft invoice a posting made or added to.
/// </summary>
public sealed class BillingPostedInvoice
{
    /// <summary>
    /// Gets or sets the invoice.
    /// </summary>
    public string InvoiceId { get; set; }

    /// <summary>
    /// Gets or sets who it bills.
    /// </summary>
    public PartyRef Party { get; set; }

    /// <summary>
    /// Gets or sets its currency.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets the name of the grouping policy that grouped its items.
    /// </summary>
    public string GroupingPolicy { get; set; }

    /// <summary>
    /// Gets or sets the key the policy grouped them under, or <see langword="null"/> for the items it left to the
    /// default grouping.
    /// </summary>
    public string GroupKey { get; set; }

    /// <summary>
    /// Gets or sets whether the posting made the draft, rather than adding to one.
    /// </summary>
    public bool Created { get; set; }

    /// <summary>
    /// Gets or sets the items it posted onto the draft.
    /// </summary>
    public List<string> ItemIds { get; set; } = [];
}

/// <summary>
/// Hears what billing review does, after it is saved, such as to start workflows.
/// </summary>
public interface IBillingReviewObserver
{
    /// <summary>
    /// Called after a review action changed items.
    /// </summary>
    /// <param name="action">The action, one of <see cref="BillableReviewActions"/>.</param>
    /// <param name="items">The items, as saved.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnReviewedAsync(string action, IReadOnlyList<BillableItem> items, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after a posting put items on draft invoices.
    /// </summary>
    /// <param name="result">What it did.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnPostedAsync(BillingPostResult result, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}

/// <summary>
/// Decides whether an automatic posting rule may post what it approves: a rule posts with the permission of the person
/// who saved it, only while they may still post billing. With no authorizer, rules only approve.
/// </summary>
public interface IBillingPostingRuleAuthorizer
{
    /// <summary>
    /// Gets whether a rule may post the items it approves.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when the person who saved it may still post billing.</returns>
    Task<bool> CanPostAsync(BillingPostingRule rule, CancellationToken cancellationToken = default);
}
