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
