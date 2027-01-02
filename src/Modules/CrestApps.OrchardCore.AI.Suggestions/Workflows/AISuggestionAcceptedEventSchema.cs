namespace CrestApps.OrchardCore.AI.Suggestions.Workflows;

internal sealed class AISuggestionAcceptedEventSchema : AISuggestionEventSchema
{
    public override string Name => nameof(AISuggestionAcceptedEvent);

    protected override string DisplayText => "AI Suggestion Accepted";

    protected override string Description => "Starts when a person accepts an AI suggestion." + InputText;
}
