using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Expenses.Workflows;

internal sealed class ApproveExpenseReportTaskSchema : ExpensesTaskSchema
{
    public override string Name => nameof(ApproveExpenseReportTask);

    protected override string DisplayText => "Approve Expense Report";

    protected override string Description => "Approves a submitted expense report, rejecting the items named.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        =>
        [
            ("Report", Text("The report's id.")),
            ("RejectedItems", Text("The ids of the items to reject, separated by commas.")),
        ];
}
