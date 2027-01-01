using CrestApps.OrchardCore.Learning.Surveys.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Learning.Surveys.Recipes;

/// <summary>
/// Describes the <c>LearningEvaluationRules</c> recipe step.
/// </summary>
internal sealed class EvaluationRulesRecipeStepSchema : RecordsRecipeStepSchemaBase
{
    private static JsonSchemaBuilder Ids(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description(description);

    private static JsonSchemaBuilder Days(string description)
        => new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(0).Maximum(EvaluationRule.MaximumDays).Description(description);

    /// <inheritdoc />
    public override string Name => LearningSurveysConstants.EvaluationRulesStep;

    /// <inheritdoc />
    protected override string EntriesName => EvaluationRulesStep.EntriesName;

    /// <inheritdoc />
    protected override string Description => "Creates or updates the training evaluation rules, matched by ItemId. A rule invites the learner, or the learner's manager, to a survey some days after a course is completed.";

    /// <inheritdoc />
    protected override string EntryDescription => "A rule that asks about completed courses.";

    /// <inheritdoc />
    protected override IEnumerable<string> RequiredEntryProperties => [nameof(EvaluationRule.DisplayText), nameof(EvaluationRule.SurveyId)];

    /// <inheritdoc />
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetEntryProperties()
        =>
        [
            (nameof(EvaluationRule.DisplayText), new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The rule's name.")),
            (nameof(EvaluationRule.Enabled), new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the rule asks anyone. Defaults to true.")),
            (nameof(EvaluationRule.SurveyId), new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The ItemId of the survey to answer. Nobody is asked while it is not open.")),
            (nameof(EvaluationRule.CourseIds), Ids("The content item ids of the courses the rule is for. With no course and no category it is for every course.")),
            (nameof(EvaluationRule.CategoryIds), Ids("The term ids of the course categories the rule is for, with the categories under them.")),
            (nameof(EvaluationRule.Who), new JsonSchemaBuilder().Type(SchemaValueType.String).Enum(Enum.GetNames<EvaluationRespondent>()).Description("Who answers. Defaults to Learner.")),
            (nameof(EvaluationRule.DaysAfterCompletion), Days("How many days after the completion the survey is sent. Defaults to 30.")),
            (nameof(EvaluationRule.MinimumDaysBetween), Days("The fewest days between two invitations of the rule about one learner. 0 asks about every course. Defaults to 30.")),
            (nameof(EvaluationRule.ShareWithLearner), new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the learner may read what their manager answers from now on. Defaults to false.")),
        ];
}
