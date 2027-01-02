namespace CrestApps.OrchardCore.Inventory.Services;

/// <summary>
/// What ordering, or changing an ordered purchase order, did.
/// </summary>
public enum PurchaseOrderOrderingOutcome
{
    /// <summary>
    /// The money terms did not change.
    /// </summary>
    Unchanged,

    /// <summary>
    /// The order is ordered.
    /// </summary>
    Ordered,

    /// <summary>
    /// The order waits for an approval before it is ordered.
    /// </summary>
    PendingApproval,

    /// <summary>
    /// Only a draft can be marked ordered.
    /// </summary>
    NotDraft,

    /// <summary>
    /// A draft without lines can't be ordered.
    /// </summary>
    NoLines,

    /// <summary>
    /// The terms of an order waiting for approval don't change.
    /// </summary>
    RefusedWhilePending,

    /// <summary>
    /// The change needs an approval, but stock has already arrived for the order.
    /// </summary>
    RefusedAfterReceipt,

    /// <summary>
    /// The order is in a currency the site doesn't manage.
    /// </summary>
    UnknownCurrency,
}
