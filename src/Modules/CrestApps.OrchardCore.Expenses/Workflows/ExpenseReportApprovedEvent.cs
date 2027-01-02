using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Expenses.Workflows;

/// <summary>Starts when an expense report is approved.</summary>
public sealed class ExpenseReportApprovedEvent(IStringLocalizer<ExpenseReportApprovedEvent> stringLocalizer) : ExpensesEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ExpenseReportApprovedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Expense Report Approved"];
}
