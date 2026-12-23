using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using CrestApps.OrchardCore.Tickets.WebForm;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Tickets.Recipes;

/// <summary>
/// Describes <see cref="TicketFormPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class TicketFormPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(TicketFormPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "A form on a page that opens a ticket: of which type, on which desk, and what the visitor reads once it is sent.",
            (nameof(TicketFormPart.TicketType), Text("The ticket type the form opens.")),
            (nameof(TicketFormPart.DeskId), Text("The desk the ticket goes to.")),
            (nameof(TicketFormPart.SuccessMessage), Text("What the visitor reads once the request is sent; empty for the default.")));
}
