namespace CrestApps.OrchardCore.AI.Suggestions.Workflows;

internal sealed class AISuggestionRejectedEventSchema : AISuggestionEventSchema
{
    public override string Name => nameof(AISuggestionRejectedEvent);

    protected override string DisplayText => "AI Suggestion Rejected";

    protected override string Description => "Starts when a person rejects an AI suggestion." + InputText;
}
