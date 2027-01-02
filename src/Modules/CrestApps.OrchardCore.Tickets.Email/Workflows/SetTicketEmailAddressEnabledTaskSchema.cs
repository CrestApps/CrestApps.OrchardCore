using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Tickets.Email.Workflows;

/// <summary>
/// Describes <see cref="SetTicketEmailAddressEnabledTask"/>.
/// </summary>
internal sealed class SetTicketEmailAddressEnabledTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(SetTicketEmailAddressEnabledTask);

    protected override string DisplayText => "Set Ticket E-mail Address On or Off";

    protected override string Description => "Turns an e-mail address mapping on or off. When off, the address's mail reaches the messaging workspace.";

    protected override string Category => "Tickets";

    protected override IEnumerable<string> Outcomes => ["Done", "NotFound"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("Mapping", WorkflowActivitySchemaBuilders.String("The mapping, by id or name. A plain string that supports Liquid."));
        yield return ("Enabled", WorkflowActivitySchemaBuilders.String("true to turn it on, false to turn it off. A plain string that supports Liquid."));
    }
}
