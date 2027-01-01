namespace CrestApps.OrchardCore.Orders.Core.Models;

/// <summary>
/// Someone's approval an order needs before it's paid: why, who asked, and what they decided.
/// </summary>
public sealed class OrderApproval
{
    public OrderApprovalStatus Status { get; set; }

    /// <summary>
    /// Gets or sets why the order needs it, such as being over the buyer's limit.
    /// </summary>
    public string Reason { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the reason, who asked and decided, and their note are only for who approves the
    /// order and the store, because the order's buyer isn't one of theirs: the buyer's own page and API then leave them out.
    /// </summary>
    public bool HidesReasonFromBuyer { get; set; }

    /// <summary>
    /// Gets or sets the total asked about, in <see cref="Currency"/>; an order that grows past it needs approval again.
    /// </summary>
    public decimal Amount { get; set; }

    public string Currency { get; set; }

    public DateTime RequestedUtc { get; set; }

    public string RequestedBy { get; set; }

    /// <summary>
    /// Gets or sets the user id of who asked, when they buy for the account: they are told the decision of an order that isn't
    /// theirs. An approval that was refused keeps neither it nor <see cref="RequestedBy"/>.
    /// </summary>
    public string RequestedByUserId { get; set; }

    public DateTime? DecidedUtc { get; set; }

    public string DecidedBy { get; set; }

    /// <summary>
    /// Gets or sets what the approver said, such as why they rejected it.
    /// </summary>
    public string Note { get; set; }

    /// <summary>
    /// Returns whether it was approved for a total of at least <paramref name="total"/>.
    /// </summary>
    public bool Covers(decimal total, string currency)
        => Status == OrderApprovalStatus.Approved && total <= Amount &&
            string.Equals(currency, Currency, StringComparison.OrdinalIgnoreCase);
}
