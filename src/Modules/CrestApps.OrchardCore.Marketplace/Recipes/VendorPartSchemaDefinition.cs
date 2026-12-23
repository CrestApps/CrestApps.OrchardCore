using CrestApps.OrchardCore.Marketplace.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Marketplace.Recipes;

/// <summary>
/// Describes <see cref="VendorPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class VendorPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(VendorPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "Names a product's vendor.",
            (nameof(VendorPart.VendorId), Text("The id of the vendor that sells the product (see the Vendors step).")));
}
