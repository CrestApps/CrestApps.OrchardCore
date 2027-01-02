using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;

namespace CrestApps.OrchardCore.Expenses.Workflows;

/// <summary>
/// Starts the expense report events once each change is saved.
/// </summary>
internal sealed class ExpenseReportWorkflowObserver : IExpenseObserver
{
    public Task OnSubmittedAsync(ExpenseReport report, CancellationToken cancellationToken = default)
        => Trigger(nameof(ExpenseReportSubmittedEvent), report);

    public Task OnApprovedAsync(ExpenseReport report, CancellationToken cancellationToken = default)
        => Trigger(nameof(ExpenseReportApprovedEvent), report);

    public Task OnRejectedAsync(ExpenseReport report, CancellationToken cancellationToken = default)
    {
        var input = ExpensesWorkflowTrigger.Of(report);
        input["Reason"] = report.RejectionReason;
        ExpensesWorkflowTrigger.Trigger(nameof(ExpenseReportRejectedEvent), input, report.ItemId);

        return Task.CompletedTask;
    }

    public Task OnReimbursedAsync(ExpenseReport report, CancellationToken cancellationToken = default)
    {
        var input = ExpensesWorkflowTrigger.Of(report);
        input["Reference"] = report.ReimbursementReference;
        ExpensesWorkflowTrigger.Trigger(nameof(ExpenseReportReimbursedEvent), input, report.ItemId);

        return Task.CompletedTask;
    }

    private static Task Trigger(string eventName, ExpenseReport report)
    {
        ExpensesWorkflowTrigger.Trigger(eventName, ExpensesWorkflowTrigger.Of(report), report.ItemId);

        return Task.CompletedTask;
    }
}
