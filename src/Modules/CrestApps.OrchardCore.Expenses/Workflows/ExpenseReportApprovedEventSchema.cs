namespace CrestApps.OrchardCore.Expenses.Workflows;

internal sealed class ExpenseReportApprovedEventSchema : ExpensesEventSchema
{
    public override string Name => nameof(ExpenseReportApprovedEvent);

    protected override string DisplayText => "Expense Report Approved";

    protected override string Description => "Starts when an expense report is approved. Input: ReportId, Number, Title, UserId, UserName, Status, Currency, Total, Reimbursable and HasPolicyExceptions.";
}
