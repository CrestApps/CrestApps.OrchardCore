using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Workflows;

/// <summary>
/// Describes <see cref="DismissQuarantinedEmailTask"/>.
/// </summary>
internal sealed class DismissQuarantinedEmailTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(DismissQuarantinedEmailTask);

    protected override string DisplayText => "Dismiss Quarantined Email";

    protected override string Description => "Dismisses a quarantined email, which is never received.";

    protected override string Category => "Email";

    protected override IEnumerable<string> Outcomes => ["Done", "NotFound"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("QuarantineItemId", WorkflowActivitySchemaBuilders.String("The quarantined email, by id. A plain string that supports Liquid."));
    }
}
