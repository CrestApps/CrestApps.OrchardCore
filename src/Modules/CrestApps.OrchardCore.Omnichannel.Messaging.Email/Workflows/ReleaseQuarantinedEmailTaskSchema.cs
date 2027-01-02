using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Workflows;

/// <summary>
/// Describes <see cref="ReleaseQuarantinedEmailTask"/>.
/// </summary>
internal sealed class ReleaseQuarantinedEmailTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(ReleaseQuarantinedEmailTask);

    protected override string DisplayText => "Release Quarantined Email";

    protected override string Description => "Releases a quarantined email, which is received as if it had just arrived.";

    protected override string Category => "Email";

    protected override IEnumerable<string> Outcomes => ["Done", "NotReleased"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("QuarantineItemId", WorkflowActivitySchemaBuilders.String("The quarantined email, by id. A plain string that supports Liquid."));
    }
}
