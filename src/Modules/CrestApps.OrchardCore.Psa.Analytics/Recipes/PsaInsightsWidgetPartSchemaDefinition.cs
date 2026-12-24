using CrestApps.OrchardCore.Psa.Analytics.Dashboard;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Psa.Analytics.Recipes;

/// <summary>
/// Describes <see cref="PsaInsightsWidgetPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class PsaInsightsWidgetPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(PsaInsightsWidgetPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "The PSA insights on the admin dashboard: the most severe open cards the viewer may see.",
            (nameof(PsaInsightsWidgetPart.MaxCards), WholeNumber("How many cards the widget shows, 1 to 20. Defaults to 5.")));
}
