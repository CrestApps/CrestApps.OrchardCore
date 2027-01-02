using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.AI.Suggestions.Workflows;

/// <summary>Starts when a person rejects an AI suggestion.</summary>
public sealed class AISuggestionRejectedEvent(IStringLocalizer<AISuggestionRejectedEvent> stringLocalizer) : AISuggestionEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AISuggestionRejectedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["AI Suggestion Rejected"];
}
