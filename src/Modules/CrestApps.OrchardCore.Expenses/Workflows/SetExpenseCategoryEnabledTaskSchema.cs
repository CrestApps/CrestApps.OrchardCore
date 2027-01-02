using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Expenses.Workflows;

internal sealed class SetExpenseCategoryEnabledTaskSchema : ExpensesTaskSchema
{
    public override string Name => nameof(SetExpenseCategoryEnabledTask);

    protected override string DisplayText => "Set Expense Category Enabled";

    protected override string Description => "Turns an expense category on or off.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        =>
        [
            ("ExpenseCategory", Text("The category, by id or name.")),
            ("Enabled", Text("true or false.")),
        ];
}
