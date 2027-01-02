using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.AI.Suggestions.Workflows;

/// <summary>Starts when an AI model writes a suggestion.</summary>
public sealed class AISuggestionCreatedEvent(IStringLocalizer<AISuggestionCreatedEvent> stringLocalizer) : AISuggestionEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AISuggestionCreatedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["AI Suggestion Created"];
}
