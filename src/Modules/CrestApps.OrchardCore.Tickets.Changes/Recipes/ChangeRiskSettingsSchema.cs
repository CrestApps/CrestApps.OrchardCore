using CrestApps.OrchardCore.Recipes.Core.Schemas;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using CrestApps.OrchardCore.Tickets.Changes.Services;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Tickets.Changes.Recipes;

/// <summary>
/// Describes <see cref="ChangeRiskSettings"/> for the Settings recipe step.
/// </summary>
internal sealed class ChangeRiskSettingsSchema : SiteSettingsSchemaBase
{
    /// <inheritdoc/>
    public override string Name => nameof(ChangeRiskSettings);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => Record(
            "The risk questionnaire of changes: its questions, the points the answers add, and the scores each risk starts from.",
            (nameof(ChangeRiskSettings.Questions), ListOf(Record(
                "A question about a change.",
                (nameof(ChangeRiskQuestion.Key), Text("The question's key, unique in the list, which the rules and the answers name.")),
                (nameof(ChangeRiskQuestion.Text), Text("The question.")),
                (nameof(ChangeRiskQuestion.Choices), TextList("The answers a person picks from."))), "The questions. Without any, the default questionnaire is used, with its own weights and scores.")),
            (nameof(ChangeRiskSettings.Weights), ListOf(Record(
                "The points a rule adds to the score when the answers meet it.",
                (nameof(ChangeRiskWeight.Rule), ConditionRuleSchema.Build("The answers that add the points. A rule without conditions adds nothing.", "The key of a question.")),
                (nameof(ChangeRiskWeight.Points), WholeNumber("The points added."))), "The weights. Every one whose rule is met adds its points.")),
            (nameof(ChangeRiskSettings.MediumFrom), WholeNumber("The least score of a medium risk change. Defaults to 3.")),
            (nameof(ChangeRiskSettings.HighFrom), WholeNumber("The least score of a high risk change, at least MediumFrom. Defaults to 6.")),
            (nameof(ChangeRiskSettings.CriticalFrom), WholeNumber("The least score of a critical risk change, at least HighFrom. Defaults to 9.")));
}
