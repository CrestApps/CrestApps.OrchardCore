namespace CrestApps.OrchardCore.AI.Suggestions.Workflows;

internal sealed class AISuggestionAutoAppliedEventSchema : AISuggestionEventSchema
{
    public override string Name => nameof(AISuggestionAutoAppliedEvent);

    protected override string DisplayText => "AI Suggestion Applied By a Rule";

    protected override string Description => "Starts when a rule applies an AI suggestion on its own, such as a triage above its desk's confidence threshold." + InputText;
}
