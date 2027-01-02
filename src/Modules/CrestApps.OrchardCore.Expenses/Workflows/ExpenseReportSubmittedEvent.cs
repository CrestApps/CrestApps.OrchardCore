using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Expenses.Workflows;

/// <summary>Starts when an expense report is submitted.</summary>
public sealed class ExpenseReportSubmittedEvent(IStringLocalizer<ExpenseReportSubmittedEvent> stringLocalizer) : ExpensesEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ExpenseReportSubmittedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Expense Report Submitted"];
}
