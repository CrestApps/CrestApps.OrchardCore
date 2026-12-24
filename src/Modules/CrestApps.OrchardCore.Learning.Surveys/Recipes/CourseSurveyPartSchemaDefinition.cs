using CrestApps.OrchardCore.Learning.Surveys.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Learning.Surveys.Recipes;

/// <summary>
/// Describes <see cref="CourseSurveyPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class CourseSurveyPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(CourseSurveyPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "Makes a course item a course survey: it names the survey of the Surveys module the item owns. The questions, the close date, anonymity and when learners see the totals are the survey's own settings.",
            (nameof(CourseSurveyPart.SurveyId), Text("The id of the survey the item owns, created on its first save.")));
}
