using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using CrestApps.OrchardCore.Surveys.Models;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Surveys.Recipes;

/// <summary>
/// Describes <see cref="SurveyPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class SurveyPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(SurveyPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "Shows a survey in a content item or a widget: inline, as a button or as a link to its public link.",
            (nameof(SurveyPart.SurveyId), Text("The id of the survey.")),
            (nameof(SurveyPart.CollectorId), Text("The id of the collector responses come through, or null for the default link.")),
            (nameof(SurveyPart.Display), Choice<SurveyEmbedDisplay>("How the survey shows.")),
            (nameof(SurveyPart.Text), Text("The text of the button or link, or null for the survey title.")));
}
