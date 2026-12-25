using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Approvals.Workflows;

internal abstract class ApprovalDelegationEventSchemaBase : WorkflowActivitySchemaDefinitionBase
{
    protected const string Input = " Input: DelegationId, DelegatorUserId, DelegatorName, DelegateUserId, DelegateName, StartsOn and EndsOn (yyyy-MM-dd), Types (comma separated) and Note.";

    protected override string Category => "Approvals";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}

internal sealed class ApprovalDelegationCreatedEventSchema : ApprovalDelegationEventSchemaBase
{
    public override string Name => nameof(ApprovalDelegationCreatedEvent);

    protected override string DisplayText => "Approval Delegation Created";

    protected override string Description => "Starts when an approver's approvals are handed to a delegate." + Input;
}

internal sealed class ApprovalDelegationRemovedEventSchema : ApprovalDelegationEventSchemaBase
{
    public override string Name => nameof(ApprovalDelegationRemovedEvent);

    protected override string DisplayText => "Approval Delegation Removed";

    protected override string Description => "Starts when a delegation is removed." + Input;
}

internal sealed class DelegateApprovalsTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    private const string Liquid = " A plain string that supports Liquid.";

    public override string Name => nameof(DelegateApprovalsTask);

    protected override string DisplayText => "Delegate Approvals";

    protected override string Description => "Hands an approver's approvals to a delegate for some days. Writes ApprovalDelegationId to the workflow output.";

    protected override string Category => "Approvals";

    protected override IEnumerable<string> Outcomes => ["Done", "Failed"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("Approver", WorkflowActivitySchemaBuilders.String("The user name or user id whose approvals are handed over." + Liquid));
        yield return ("Delegate", WorkflowActivitySchemaBuilders.String("The user name or user id who decides in their place." + Liquid));
        yield return ("StartsOn", WorkflowActivitySchemaBuilders.String("The first day, yyyy-MM-dd." + Liquid));
        yield return ("EndsOn", WorkflowActivitySchemaBuilders.String("The last day, yyyy-MM-dd." + Liquid));
        yield return ("Types", WorkflowActivitySchemaBuilders.String("Approval types separated by commas; empty for every type." + Liquid));
        yield return ("Note", WorkflowActivitySchemaBuilders.String("An optional note." + Liquid));
    }
}
