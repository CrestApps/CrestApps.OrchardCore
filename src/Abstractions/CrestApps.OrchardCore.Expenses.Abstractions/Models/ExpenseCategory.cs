using CrestApps.Core.Models;
using CrestApps.OrchardCore.Models;

namespace CrestApps.OrchardCore.Expenses.Models;

/// <summary>
/// What an expense is for, such as Travel, Meals or Mileage (plan M14 D): its accounting code, tax category, whether its
/// expenses are billed to customers by default, and the amount above which a receipt is needed.
/// </summary>
public sealed class ExpenseCategory : CatalogItem, IAuditedModel
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets what the category is for.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets how its expenses are entered: an amount, a distance priced by the mileage rate, or a day's allowance.
    /// </summary>
    public ExpenseCategoryKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the general ledger code the accounting system books its expenses to.
    /// </summary>
    public string GlCode { get; set; }

    /// <summary>
    /// Gets or sets the tax category of its expenses when they are billed to a customer.
    /// </summary>
    public string TaxCategoryCode { get; set; }

    /// <summary>
    /// Gets or sets whether a new expense of the category is billed to the customer it is for.
    /// </summary>
    public bool BillableByDefault { get; set; }

    /// <summary>
    /// Gets or sets the amount, in the base currency, above which an expense needs a receipt; <see langword="null"/> for
    /// never, 0 for always.
    /// </summary>
    public decimal? ReceiptRequiredAbove { get; set; }

    /// <summary>
    /// Gets or sets the allowance of a day, for a per-diem category, in the base currency.
    /// </summary>
    public decimal? DailyAllowance { get; set; }

    /// <summary>
    /// Gets or sets the percent added to an expense's cost when it is billed to a customer, such as 10; an agreement's
    /// own expense terms win over it.
    /// </summary>
    public decimal? MarkupPercent { get; set; }

    /// <summary>
    /// Gets or sets whether it can be chosen.
    /// </summary>
    public bool Enabled { get; set; } = true;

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
}
