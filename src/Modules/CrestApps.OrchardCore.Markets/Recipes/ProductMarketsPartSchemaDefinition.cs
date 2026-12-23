using CrestApps.OrchardCore.Markets.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Markets.Recipes;

/// <summary>
/// Describes <see cref="ProductMarketsPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class ProductMarketsPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(ProductMarketsPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "The markets a product isn't sold in, kept on the product beside its product part.",
            (nameof(ProductMarketsPart.NotSoldIn), TextList("The ids of the markets the product isn't sold in.")));
}
