using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Expenses.Workflows;

/// <summary>Starts when an expense report is marked reimbursed.</summary>
public sealed class ExpenseReportReimbursedEvent(IStringLocalizer<ExpenseReportReimbursedEvent> stringLocalizer) : ExpensesEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ExpenseReportReimbursedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Expense Report Reimbursed"];
}
