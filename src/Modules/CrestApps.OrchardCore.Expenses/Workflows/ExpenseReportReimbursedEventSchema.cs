namespace CrestApps.OrchardCore.Expenses.Workflows;

internal sealed class ExpenseReportReimbursedEventSchema : ExpensesEventSchema
{
    public override string Name => nameof(ExpenseReportReimbursedEvent);

    protected override string DisplayText => "Expense Report Reimbursed";

    protected override string Description => "Starts when an expense report is marked reimbursed. Input: ReportId, Number, Title, UserId, UserName, Currency, Reimbursable and Reference.";
}
