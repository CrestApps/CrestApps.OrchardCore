using System.Security.Claims;
using CrestApps.OrchardCore.Expenses.Models;

namespace CrestApps.OrchardCore.Expenses.Services;

/// <summary>
/// Who sees which expense reports (R12): people see their own; <see cref="ExpensesPermissions.ViewAllExpenses"/> sees
/// all. Every list, data set, attachment access and output goes through it.
/// </summary>
public interface IExpenseAccessService
{
    /// <summary>
    /// Gets the reports a person may see.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The scope, or <see langword="null"/> when they may see none.</returns>
    Task<ExpenseScope> GetScopeAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets whether a person may see a report and its receipts.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="report">The report.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether they may.</returns>
    Task<bool> CanViewAsync(ClaimsPrincipal user, ExpenseReport report, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets whether a person may change a report: its own person while it is a draft or rejected.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="report">The report.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether they may.</returns>
    Task<bool> CanEditAsync(ClaimsPrincipal user, ExpenseReport report, CancellationToken cancellationToken = default);
}
