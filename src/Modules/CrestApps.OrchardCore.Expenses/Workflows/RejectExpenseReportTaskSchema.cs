using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Expenses.Workflows;

internal sealed class RejectExpenseReportTaskSchema : ExpensesTaskSchema
{
    public override string Name => nameof(RejectExpenseReportTask);

    protected override string DisplayText => "Reject Expense Report";

    protected override string Description => "Rejects a submitted expense report; its person can change and submit it again.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        =>
        [
            ("Report", Text("The report's id.")),
            ("Reason", Text("Why it is rejected.")),
        ];
}
