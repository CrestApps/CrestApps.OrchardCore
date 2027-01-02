using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Expenses.Models;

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
