using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.AI.Suggestions.Workflows;

/// <summary>Starts when a person accepts an AI suggestion.</summary>
public sealed class AISuggestionAcceptedEvent(IStringLocalizer<AISuggestionAcceptedEvent> stringLocalizer) : AISuggestionEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AISuggestionAcceptedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["AI Suggestion Accepted"];
}
