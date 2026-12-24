using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Inventory.Recipes;

/// <summary>
/// Describes <see cref="SupplierPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class SupplierPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(SupplierPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "Makes an account a supplier that purchase orders and requisitions can name.",
            (nameof(SupplierPart.IsSupplier), Flag("Whether the account is a supplier, offered when a purchase order or a requisition line names one.")),
            (nameof(SupplierPart.SupplierCode), Text("The business's own code for the supplier, such as NW-01.")),
            (nameof(SupplierPart.OrderEmail), Text("The e-mail address purchase orders are sent to, copied onto a new purchase order.")),
            (nameof(SupplierPart.AccountNumber), Text("The business's customer number with the supplier, quoted when it orders.")),
            (nameof(SupplierPart.LeadTimeDays), WholeNumber("How many days the supplier usually takes to deliver, or null when unknown.", optional: true)),
            (nameof(SupplierPart.Currency), Text("The ISO 4217 code of the currency the supplier prices in, or null for the store's first currency.")));
}
