using CrestApps.OrchardCore.Expenses.Models;

namespace CrestApps.OrchardCore.Expenses.Drivers;

/// <summary>
/// An expense policy in its list, with its category's name.
/// </summary>
public class ExpensePolicyRowViewModel
{
    /// <summary>Gets or sets the policy.</summary>
    public ExpensePolicy Policy { get; set; }

    /// <summary>Gets or sets its category's name, or <see langword="null"/> for every category.</summary>
    public string CategoryName { get; set; }
}
