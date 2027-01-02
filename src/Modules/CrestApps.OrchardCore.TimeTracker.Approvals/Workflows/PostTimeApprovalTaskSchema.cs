using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Workflows;

internal sealed class PostTimeApprovalTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(PostTimeApprovalTask);

    protected override string DisplayText => "Post Time Approval";

    protected override string Description => "Posts an approved time approval again, such as after posting failed. Posting again changes nothing that is posted.";

    protected override string Category => "Time Tracker";

    protected override IEnumerable<string> Outcomes => ["Done", "Failed"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("ApprovalId", WorkflowActivitySchemaBuilders.String("The time approval's id. A plain string that supports Liquid."));
    }
}
