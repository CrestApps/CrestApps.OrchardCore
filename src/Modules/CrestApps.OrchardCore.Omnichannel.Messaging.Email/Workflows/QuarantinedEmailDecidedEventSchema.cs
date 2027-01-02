using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Workflows;

/// <summary>
/// Describes <see cref="QuarantinedEmailDecidedEvent"/>.
/// </summary>
internal sealed class QuarantinedEmailDecidedEventSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(QuarantinedEmailDecidedEvent);

    protected override string DisplayText => "Quarantined Email Released or Dismissed";

    protected override string Description => "Starts when a quarantined email is released or dismissed. Input: QuarantineItemId, AddressId, ServiceAddress, Sender, Subject, Cause and Status (Released or Dismissed).";

    protected override string Category => "Email";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}
