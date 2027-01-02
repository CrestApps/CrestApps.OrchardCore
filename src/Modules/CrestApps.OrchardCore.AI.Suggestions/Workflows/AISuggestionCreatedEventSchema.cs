namespace CrestApps.OrchardCore.AI.Suggestions.Workflows;

internal sealed class AISuggestionCreatedEventSchema : AISuggestionEventSchema
{
    public override string Name => nameof(AISuggestionCreatedEvent);

    protected override string DisplayText => "AI Suggestion Created";

    protected override string Description => "Starts when an AI model writes a suggestion." + InputText;
}
