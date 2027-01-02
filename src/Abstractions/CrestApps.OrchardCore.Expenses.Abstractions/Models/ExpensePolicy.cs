using CrestApps.Core.Models;
using CrestApps.OrchardCore.Models;

namespace CrestApps.OrchardCore.Expenses.Models;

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
