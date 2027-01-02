using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Workflows;

internal sealed class RecallTimeApprovalTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(RecallTimeApprovalTask);

    protected override string DisplayText => "Recall Time Approval";

    protected override string Description => "Recalls a submitted or approved time approval; refused once one of its billable items is on an invoice.";

    protected override string Category => "Time Tracker";

    protected override IEnumerable<string> Outcomes => ["Done", "Failed"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("ApprovalId", WorkflowActivitySchemaBuilders.String("The time approval's id. A plain string that supports Liquid."));
        yield return ("Reason", WorkflowActivitySchemaBuilders.String("Why it is recalled. A plain string that supports Liquid."));
    }
}
