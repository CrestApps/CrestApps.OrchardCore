using CrestApps.OrchardCore.Classifieds.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Classifieds.Recipes;

/// <summary>
/// Describes <see cref="ClassifiedUpgradePart"/> to CrestApps Recipes.
/// </summary>
internal sealed class ClassifiedUpgradePartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(ClassifiedUpgradePart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "Makes a product an upgrade for a posted listing: buying it for a listing features it, or bumps it to the top.",
            (nameof(ClassifiedUpgradePart.Kind), Choice<ClassifiedUpgradeKind>("What the upgrade does to the listing it is bought for.")),
            (nameof(ClassifiedUpgradePart.Days), WholeNumber("How many days a feature lasts.")));
}
