using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Workflows;

/// <summary>
/// Describes <see cref="EmailQuarantinedEvent"/>.
/// </summary>
internal sealed class EmailQuarantinedEventSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(EmailQuarantinedEvent);

    protected override string DisplayText => "Email Quarantined";

    protected override string Description => "Starts when an inbound email is quarantined. Input: QuarantineItemId, AddressId, ServiceAddress, Sender, Subject, Cause and Status.";

    protected override string Category => "Email";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}
