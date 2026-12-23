using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using CrestApps.OrchardCore.Tickets.Models;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Tickets.Recipes;

/// <summary>
/// Describes <see cref="TicketCategoryPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class TicketCategoryPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(TicketCategoryPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "What a ticket category gives the tickets filed under it, on a taxonomy term (the TicketCategory term type). Every value is optional: a sub-category takes what it leaves empty from the nearest category above it that sets it.",
            (nameof(TicketCategoryPart.DeskId), Text("The desk a new ticket of the category goes to.")),
            (nameof(TicketCategoryPart.TeamId), Text("The team a new ticket of the category goes to.")),
            (nameof(TicketCategoryPart.PriorityId), Text("The priority a new ticket of the category starts with.")),
            (nameof(TicketCategoryPart.ServiceLevelPolicyId), Text("The service-level policy of the category's tickets, after the account's.")),
            (nameof(TicketCategoryPart.HiddenFromCustomers), Flag("Whether customers can't choose the category (or those under it) in the portal and the web form.")),
            (nameof(TicketCategoryPart.CustomerDescription), Text("What customers read about the category when they choose it.")));
}
