using CrestApps.OrchardCore.Expenses.Models;

namespace CrestApps.OrchardCore.Expenses.Services;

/// <summary>
/// Hears about expense reports after each change is saved, such as to bill, cost or reimburse them, or to start
/// workflows. Register one with <c>services.AddExpenseObserver&lt;T&gt;()</c>.
/// </summary>
public interface IExpenseObserver
{
    /// <summary>
    /// Called after a report is created, changed or deleted.
    /// </summary>
    /// <param name="report">The report.</param>
    /// <param name="change">Created, Updated or Deleted.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnChangedAsync(ExpenseReport report, string change, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after a report is submitted.
    /// </summary>
    /// <param name="report">The report.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnSubmittedAsync(ExpenseReport report, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after a report is approved.
    /// </summary>
    /// <param name="report">The report.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnApprovedAsync(ExpenseReport report, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after a report is rejected.
    /// </summary>
    /// <param name="report">The report.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnRejectedAsync(ExpenseReport report, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after a report is marked reimbursed.
    /// </summary>
    /// <param name="report">The report.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnReimbursedAsync(ExpenseReport report, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
