using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Tickets.Email.Workflows;

/// <summary>
/// Describes <see cref="TicketEmailAddressChangedEvent"/>.
/// </summary>
internal sealed class TicketEmailAddressChangedEventSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => TicketsEmailConstants.Events.AddressChanged;

    protected override string DisplayText => "Ticket E-mail Address Changed";

    protected override string Description => "Starts when an e-mail address is mapped to a desk, changed or unmapped. Input: MappingId, Name, AddressId, DeskId, Enabled and Change (Created, Updated or Deleted).";

    protected override string Category => "Tickets";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}
