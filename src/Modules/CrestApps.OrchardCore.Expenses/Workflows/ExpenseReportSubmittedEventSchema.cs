namespace CrestApps.OrchardCore.Expenses.Workflows;

internal sealed class ExpenseReportSubmittedEventSchema : ExpensesEventSchema
{
    public override string Name => nameof(ExpenseReportSubmittedEvent);

    protected override string DisplayText => "Expense Report Submitted";

    protected override string Description => "Starts when an expense report is submitted. Input: ReportId, Number, Title, UserId, UserName, Status, Currency, Total, Reimbursable and HasPolicyExceptions.";
}
