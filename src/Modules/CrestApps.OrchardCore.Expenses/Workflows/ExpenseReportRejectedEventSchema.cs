namespace CrestApps.OrchardCore.Expenses.Workflows;

internal sealed class ExpenseReportRejectedEventSchema : ExpensesEventSchema
{
    public override string Name => nameof(ExpenseReportRejectedEvent);

    protected override string DisplayText => "Expense Report Rejected";

    protected override string Description => "Starts when an expense report is rejected. Input: ReportId, Number, Title, UserId, UserName, Status, Currency, Total and Reason.";
}
