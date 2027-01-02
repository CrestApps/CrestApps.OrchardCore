using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Expenses.Workflows;

/// <summary>Starts when an expense report is rejected.</summary>
public sealed class ExpenseReportRejectedEvent(IStringLocalizer<ExpenseReportRejectedEvent> stringLocalizer) : ExpensesEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ExpenseReportRejectedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Expense Report Rejected"];
}
