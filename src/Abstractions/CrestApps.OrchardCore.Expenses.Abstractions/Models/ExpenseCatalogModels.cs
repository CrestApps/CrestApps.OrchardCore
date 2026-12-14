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

/// <summary>
/// How the expenses of a category are entered.
/// </summary>
public enum ExpenseCategoryKind
{
    /// <summary>An amount, from a receipt.</summary>
    Standard,

    /// <summary>A distance, priced by the mileage rate of the day.</summary>
    Mileage,

    /// <summary>A number of days, priced by the category's daily allowance.</summary>
    PerDiem,
}

/// <summary>
/// An expense policy (plan M14 D rule 1): limits per item and per day for a category (or every category) and the roles it
/// applies to, the receipt rule and the currencies allowed. An item outside a policy needs a justification and goes to
/// the policy-exception stage of its approval.
/// </summary>
public sealed class ExpensePolicy : CatalogItem, IAuditedModel
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets what the policy is for.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the category it applies to, or <see langword="null"/> for every category.
    /// </summary>
    public string CategoryId { get; set; }

    /// <summary>
    /// Gets or sets the roles whose people it applies to; empty for everyone.
    /// </summary>
    public List<string> RoleNames { get; set; } = [];

    /// <summary>
    /// Gets or sets the most one item may be, in the base currency; <see langword="null"/> for no limit.
    /// </summary>
    public decimal? LimitPerItem { get; set; }

    /// <summary>
    /// Gets or sets the most the items of one day may come to, in the base currency; <see langword="null"/> for no
    /// limit.
    /// </summary>
    public decimal? LimitPerDay { get; set; }

    /// <summary>
    /// Gets or sets the amount, in the base currency, above which an item needs a receipt; <see langword="null"/> to keep
    /// the category's rule.
    /// </summary>
    public decimal? ReceiptRequiredAbove { get; set; }

    /// <summary>
    /// Gets or sets the currencies expenses may be in; empty for any.
    /// </summary>
    public List<string> AllowedCurrencies { get; set; } = [];

    /// <summary>
    /// Gets or sets whether it applies.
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

/// <summary>
/// What a unit of distance is paid at, from a day on (plan M14 E), such as 0.70 a mile from 1 January.
/// </summary>
public sealed class MileageRate : CatalogItem, IAuditedModel
{
    /// <summary>
    /// Gets or sets the name, such as Standard rate 2026.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the first day the rate is paid.
    /// </summary>
    public DateOnly EffectiveFrom { get; set; }

    /// <summary>
    /// Gets or sets what a unit is paid, in <see cref="Currency"/>.
    /// </summary>
    public decimal RatePerUnit { get; set; }

    /// <summary>
    /// Gets or sets the unit: <c>km</c> or <c>mi</c>.
    /// </summary>
    public string Unit { get; set; } = "km";

    /// <summary>
    /// Gets or sets the currency of the rate.
    /// </summary>
    public string Currency { get; set; }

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

/// <summary>
/// The settings of expenses, under Settings &gt; Expenses.
/// </summary>
public sealed class ExpenseSettings
{
    /// <summary>
    /// Gets or sets the pay code reimbursements are paid under, or <see langword="null"/> to give payroll no pay inputs.
    /// </summary>
    public string ReimbursementPayCodeId { get; set; }

    /// <summary>
    /// Gets or sets how many days of difference still count as the same day when looking for duplicate expenses.
    /// </summary>
    public int DuplicateWindowDays { get; set; }
}

/// <summary>
/// The expense terms of an agreement, kept on it by the Expenses Billing bridge: whether expenses charged to it are
/// billed, and the percent added to their cost.
/// </summary>
public sealed class AgreementExpenseTerms
{
    /// <summary>
    /// Gets or sets whether expenses charged to the agreement are billed to its account; a fixed-price agreement bills
    /// none whatever this says.
    /// </summary>
    public bool Billable { get; set; } = true;

    /// <summary>
    /// Gets or sets the percent added to an expense's cost to bill it, such as 10.
    /// </summary>
    public decimal MarkupPercent { get; set; }
}
