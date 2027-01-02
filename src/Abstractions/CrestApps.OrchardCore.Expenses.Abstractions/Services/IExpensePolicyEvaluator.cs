using CrestApps.OrchardCore.Expenses.Models;

namespace CrestApps.OrchardCore.Expenses.Services;

/// <summary>
/// Checks expense items against the expense policies (plan M14 D rule 1).
/// </summary>
public interface IExpensePolicyEvaluator
{
    /// <summary>
    /// Finds what is outside policy in an item: over the item or daily limit of its category, missing a receipt, or in a
    /// currency not allowed.
    /// </summary>
    /// <param name="report">The report the item is on, with its other items.</param>
    /// <param name="item">The item, with its converted amount.</param>
    /// <param name="roleNames">The roles of the report's person.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The findings, one of <see cref="ExpensesConstants.PolicyFlags"/> each; empty within policy.</returns>
    Task<IReadOnlyList<string>> EvaluateAsync(ExpenseReport report, ExpenseItem item, IReadOnlyCollection<string> roleNames, CancellationToken cancellationToken = default);
}
