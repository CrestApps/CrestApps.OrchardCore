using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.AI.Suggestions.Workflows;

/// <summary>Starts when a person undoes what an AI suggestion changed.</summary>
public sealed class AISuggestionUndoneEvent(IStringLocalizer<AISuggestionUndoneEvent> stringLocalizer) : AISuggestionEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AISuggestionUndoneEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["AI Suggestion Undone"];
}
