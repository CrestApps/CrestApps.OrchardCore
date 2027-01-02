using CrestApps.OrchardCore.Expenses.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Expenses.Workflows;

/// <summary>
/// Starts an Expenses event after the current unit of work.
/// </summary>
internal static class ExpensesWorkflowTrigger
{
    public static void Trigger(string eventName, IDictionary<string, object> input, string correlationId)
        => ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(eventName, input, correlationId));

    // Ids and what describes the report, and its totals: approvers' workflows route on the amount.
    public static Dictionary<string, object> Of(ExpenseReport report)
        => new()
        {
            ["ReportId"] = report.ItemId,
            ["Number"] = report.Number,
            ["Title"] = report.Title,
            ["UserId"] = report.UserId,
            ["UserName"] = report.UserName,
            ["Status"] = report.Status.ToString(),
            ["Currency"] = report.Currency,
            ["Total"] = report.Total,
            ["Reimbursable"] = report.Reimbursable,
            ["HasPolicyExceptions"] = report.HasPolicyExceptions,
        };
}
