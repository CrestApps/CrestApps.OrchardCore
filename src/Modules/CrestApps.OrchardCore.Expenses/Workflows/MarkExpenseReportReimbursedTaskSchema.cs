using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Expenses.Workflows;

internal sealed class MarkExpenseReportReimbursedTaskSchema : ExpensesTaskSchema
{
    public override string Name => nameof(MarkExpenseReportReimbursedTask);

    protected override string DisplayText => "Mark Expense Report Reimbursed";

    protected override string Description => "Records that an approved expense report was paid back.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        =>
        [
            ("Report", Text("The report's id.")),
            ("Reference", Text("The payment, export or pay run that paid it back.")),
        ];
}
