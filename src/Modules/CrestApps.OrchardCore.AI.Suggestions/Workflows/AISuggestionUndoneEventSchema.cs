namespace CrestApps.OrchardCore.AI.Suggestions.Workflows;

internal sealed class AISuggestionUndoneEventSchema : AISuggestionEventSchema
{
    public override string Name => nameof(AISuggestionUndoneEvent);

    protected override string DisplayText => "AI Suggestion Undone";

    protected override string Description => "Starts when a person undoes what an AI suggestion changed." + InputText;
}
