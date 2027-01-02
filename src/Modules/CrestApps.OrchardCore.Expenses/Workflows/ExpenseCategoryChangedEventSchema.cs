namespace CrestApps.OrchardCore.Expenses.Workflows;

internal sealed class ExpenseCategoryChangedEventSchema : ExpensesEventSchema
{
    public override string Name => nameof(ExpenseCategoryChangedEvent);

    protected override string DisplayText => "Expense Category Changed";

    protected override string Description => "Starts when an expense category is added, changed or removed. Input: CategoryId, Name, Kind, Enabled and Change (Created, Updated or Deleted).";
}
