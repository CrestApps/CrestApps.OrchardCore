using CrestApps.OrchardCore.ProfessionalServices.Analytics.Dashboard;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Recipes;

/// <summary>
/// Describes <see cref="ProfessionalServicesInsightsWidgetPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class ProfessionalServicesInsightsWidgetPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(ProfessionalServicesInsightsWidgetPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "The professional services insights on the admin dashboard: the most severe open cards the viewer may see.",
            (nameof(ProfessionalServicesInsightsWidgetPart.MaxCards), WholeNumber("How many cards the widget shows, 1 to 20. Defaults to 5.")));
}
