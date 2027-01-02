using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Workflows;

internal sealed class SubmitTimeApprovalTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(SubmitTimeApprovalTask);

    protected override string DisplayText => "Submit Time Approval";

    protected override string Description => "Submits the period of a day of a person's time for approval.";

    protected override string Category => "Time Tracker";

    protected override IEnumerable<string> Outcomes => ["Done", "Failed"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("UserId", WorkflowActivitySchemaBuilders.String("The person, by user id. A plain string that supports Liquid."));
        yield return ("Date", WorkflowActivitySchemaBuilders.String("A day of the period, yyyy-MM-dd in the person's time zone. A plain string that supports Liquid."));
    }
}
