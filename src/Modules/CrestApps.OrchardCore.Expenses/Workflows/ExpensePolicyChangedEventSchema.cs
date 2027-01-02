namespace CrestApps.OrchardCore.Expenses.Workflows;

internal sealed class ExpensePolicyChangedEventSchema : ExpensesEventSchema
{
    public override string Name => nameof(ExpensePolicyChangedEvent);

    protected override string DisplayText => "Expense Policy Changed";

    protected override string Description => "Starts when an expense policy is added, changed or removed. Input: PolicyId, Name, CategoryId, Enabled and Change (Created, Updated or Deleted).";
}
