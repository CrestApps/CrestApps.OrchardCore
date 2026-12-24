using CrestApps.OrchardCore.Learning.Assessments.Models;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Learning.Assessments.Recipes;

/// <summary>
/// Describes <see cref="QuizPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class QuizPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(QuizPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "Makes a course item a quiz: it names the survey of the Surveys module the quiz owns, where its questions, pools, time limit, attempts, pass mark and review settings live, and how the course combines the learner's attempts.",
            (nameof(QuizPart.SurveyId), Text("The id of the survey the quiz owns, created on its first save.")),
            (nameof(QuizPart.GradingMethod), Choice<GradingMethod>("How the scores of the learner's attempts combine into the quiz grade.")));
}
