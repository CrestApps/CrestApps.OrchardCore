using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Tickets.Email.Workflows;

/// <summary>
/// Describes <see cref="TicketEmailReceivedEvent"/>.
/// </summary>
internal sealed class TicketEmailReceivedEventSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => TicketsEmailConstants.Events.EmailReceived;

    protected override string DisplayText => "Ticket E-mail Received";

    protected override string Description => "Starts when an e-mail opens a ticket or is added to one. Input: TicketId, Number, DeskId, AddressId, Sender and Kind (NewTicket, Reply, AgentReply, Note or FollowUp).";

    protected override string Category => "Tickets";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}
