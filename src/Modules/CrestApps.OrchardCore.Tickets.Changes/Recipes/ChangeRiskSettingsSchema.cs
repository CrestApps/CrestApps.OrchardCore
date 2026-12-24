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
            "The risk questionnaire of changes: its questions, the points the answers add and the score each risk starts at.",
            (nameof(ChangeRiskSettings.Questions), ListOf(Record(
                "A question of the risk questionnaire.",
                (nameof(ChangeRiskQuestion.Key), Text("The question's key, which the rules and the answers name, such as outage.")),
                (nameof(ChangeRiskQuestion.Text), Text("The question.")),
                (nameof(ChangeRiskQuestion.Choices), TextList("The answers a person picks from."))), "The questions.")),
            (nameof(ChangeRiskSettings.Weights), ListOf(Record(
                "The points a rule adds to the score when the answers meet it.",
                (nameof(ChangeRiskWeight.Rule), ConditionRuleSchema.Build("When the points are added.", "The key of a question.")),
                (nameof(ChangeRiskWeight.Points), WholeNumber("The points."))), "The points the answers add.")),
            (nameof(ChangeRiskSettings.MediumFrom), WholeNumber("The least score of a medium risk change. Defaults to 3.")),
            (nameof(ChangeRiskSettings.HighFrom), WholeNumber("The least score of a high risk change. Defaults to 6.")),
            (nameof(ChangeRiskSettings.CriticalFrom), WholeNumber("The least score of a critical risk change. Defaults to 9.")));
}
