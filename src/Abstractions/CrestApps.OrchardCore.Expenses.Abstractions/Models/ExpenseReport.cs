using CrestApps.Core.Models;
using CrestApps.OrchardCore.Models;

namespace CrestApps.OrchardCore.Expenses.Models;

/// <summary>
/// A person's expense report (plan M14 E): its items, totals, status and approval. It moves Draft, Submitted, then
/// Approved or Rejected, then Reimbursed once what the person paid is paid back.
/// </summary>
public sealed class ExpenseReport : CatalogItem, IAuditedModel
{
    /// <summary>
    /// Gets or sets the number, such as EXP-00042.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets the title, such as Customer visit, March.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the user who spent the money.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the user's name, kept for lists.
    /// </summary>
    public string UserName { get; set; }

    /// <summary>
    /// Gets or sets the user's staff member, when Staff knows them.
    /// </summary>
    public string StaffMemberId { get; set; }

    /// <summary>
    /// Gets or sets the first day of the report's period.
    /// </summary>
    public DateOnly? PeriodStart { get; set; }

    /// <summary>
    /// Gets or sets the last day of the report's period.
    /// </summary>
    public DateOnly? PeriodEnd { get; set; }

    /// <summary>
    /// Gets or sets where the report stands.
    /// </summary>
    public ExpenseReportStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the currency its items are converted to and it is reimbursed in: the base currency.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets the items.
    /// </summary>
    public List<ExpenseItem> Items { get; set; } = [];

    /// <summary>
    /// Gets or sets the approval request it waits on, when Approvals made one.
    /// </summary>
    public string ApprovalRequestId { get; set; }

    /// <summary>
    /// Gets or sets when it was submitted, in UTC.
    /// </summary>
    public DateTime? SubmittedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it was approved or rejected, in UTC.
    /// </summary>
    public DateTime? DecidedUtc { get; set; }

    /// <summary>
    /// Gets or sets who approved or rejected it.
    /// </summary>
    public string DecidedBy { get; set; }

    /// <summary>
    /// Gets or sets why it was rejected.
    /// </summary>
    public string RejectionReason { get; set; }

    /// <summary>
    /// Gets or sets when it was reimbursed, in UTC.
    /// </summary>
    public DateTime? ReimbursedUtc { get; set; }

    /// <summary>
    /// Gets or sets the payment, export or pay run that reimbursed it.
    /// </summary>
    public string ReimbursementReference { get; set; }

    /// <summary>
    /// Gets or sets the pay run or export that took its reimbursement pay input, or <see langword="null"/>.
    /// </summary>
    public string PayInputConsumerId { get; set; }

    /// <summary>
    /// Gets or sets when it was created, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it was last changed, in UTC.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }

    /// <summary>
    /// Gets or sets the user who created it.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// Gets or sets the name of the user who created it.
    /// </summary>
    public string Author { get; set; }

    /// <summary>
    /// Gets what the items come to, converted to the report's currency.
    /// </summary>
    public decimal Total
        => Items?.Sum(item => item.ConvertedAmount) ?? 0m;

    /// <summary>
    /// Gets what is paid back to the person: the approved items they paid themselves.
    /// </summary>
    public decimal Reimbursable
        => Items?.Where(item => item.PaymentMethod == ExpensePaymentMethod.Personal && item.Status != ExpenseItemStatus.Rejected).Sum(item => item.ConvertedAmount) ?? 0m;

    /// <summary>
    /// Gets what is billed on to customers, at cost.
    /// </summary>
    public decimal Billable
        => Items?.Where(item => item.Billable && item.Status != ExpenseItemStatus.Rejected).Sum(item => item.ConvertedAmount) ?? 0m;

    /// <summary>
    /// Gets whether any item is outside policy.
    /// </summary>
    public bool HasPolicyExceptions
        => Items?.Any(item => item.PolicyFlags?.Count > 0) == true;
}
