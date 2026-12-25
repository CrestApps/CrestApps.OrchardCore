using CrestApps.Core.Models;
using CrestApps.OrchardCore.Models;
using CrestApps.OrchardCore.Records;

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

/// <summary>
/// Where an expense report stands.
/// </summary>
public enum ExpenseReportStatus
{
    /// <summary>Being written; its person may change it.</summary>
    Draft,

    /// <summary>Waiting for approval.</summary>
    Submitted,

    /// <summary>Approved: billed on, costed and reimbursed.</summary>
    Approved,

    /// <summary>Rejected; its person may change and submit it again.</summary>
    Rejected,

    /// <summary>Approved and paid back.</summary>
    Reimbursed,
}

/// <summary>
/// Who paid an expense.
/// </summary>
public enum ExpensePaymentMethod
{
    /// <summary>The person, who is paid back.</summary>
    Personal,

    /// <summary>A company card, which is not paid back.</summary>
    CompanyCard,
}

/// <summary>
/// Where an item of an approved or rejected report stands: a report can be approved with some items rejected.
/// </summary>
public enum ExpenseItemStatus
{
    /// <summary>Decided with its report.</summary>
    Pending,

    /// <summary>Approved.</summary>
    Approved,

    /// <summary>Rejected: not billed, costed or paid back.</summary>
    Rejected,
}

/// <summary>
/// An item of an expense report (plan M14 E).
/// </summary>
public sealed class ExpenseItem
{
    /// <summary>
    /// Gets or sets the id, unique within the report.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the day it was spent.
    /// </summary>
    public DateOnly Date { get; set; }

    /// <summary>
    /// Gets or sets the category.
    /// </summary>
    public string CategoryId { get; set; }

    /// <summary>
    /// Gets or sets the category's name, kept for lists.
    /// </summary>
    public string CategoryName { get; set; }

    /// <summary>
    /// Gets or sets what it was.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets who was paid, such as the airline or the restaurant.
    /// </summary>
    public string Merchant { get; set; }

    /// <summary>
    /// Gets or sets the distance or the days, for a mileage or per-diem category.
    /// </summary>
    public decimal? Quantity { get; set; }

    /// <summary>
    /// Gets or sets what was paid, in <see cref="Currency"/>.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Gets or sets the currency it was paid in.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets the rate from <see cref="Currency"/> to the report's currency on <see cref="Date"/>; 1 in the same
    /// currency.
    /// </summary>
    public decimal ExchangeRate { get; set; } = 1m;

    /// <summary>
    /// Gets or sets the amount in the report's currency, at the rate of the expense's day, rounded to the cent.
    /// </summary>
    public decimal ConvertedAmount { get; set; }

    /// <summary>
    /// Gets or sets the tax included in the amount, in <see cref="Currency"/>.
    /// </summary>
    public decimal TaxAmount { get; set; }

    /// <summary>
    /// Gets or sets who paid.
    /// </summary>
    public ExpensePaymentMethod PaymentMethod { get; set; }

    /// <summary>
    /// Gets or sets the record it was for, such as a ticket, a project or a work order.
    /// </summary>
    public RecordRef Subject { get; set; }

    /// <summary>
    /// Gets or sets the customer account it was for, when any.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets the agreement it is charged to, when any.
    /// </summary>
    public string AgreementId { get; set; }

    /// <summary>
    /// Gets or sets the project it was for, when any.
    /// </summary>
    public string ProjectId { get; set; }

    /// <summary>
    /// Gets or sets whether it is billed on to the customer.
    /// </summary>
    public bool Billable { get; set; }

    /// <summary>
    /// Gets or sets the receipt, an attachment of the report.
    /// </summary>
    public string ReceiptAttachmentId { get; set; }

    /// <summary>
    /// Gets or sets the policy findings, one of <see cref="ExpensesConstants.PolicyFlags"/> each.
    /// </summary>
    public List<string> PolicyFlags { get; set; } = [];

    /// <summary>
    /// Gets or sets why the person spent outside policy; required when <see cref="PolicyFlags"/> has any.
    /// </summary>
    public string Justification { get; set; }

    /// <summary>
    /// Gets or sets the other expense, as <c>{reportId}:{itemId}</c>, with the same amount, merchant and day: a warning, not a
    /// refusal.
    /// </summary>
    public string PossibleDuplicateOf { get; set; }

    /// <summary>
    /// Gets or sets where the item stands once its report is decided.
    /// </summary>
    public ExpenseItemStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the billable item an approved rebillable expense made, when the Expenses Billing bridge is on.
    /// </summary>
    public string BillableItemId { get; set; }
}
