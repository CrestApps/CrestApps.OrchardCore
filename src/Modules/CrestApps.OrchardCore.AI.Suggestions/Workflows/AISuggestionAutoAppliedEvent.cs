using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.AI.Suggestions.Workflows;

/// <summary>Starts when a rule applies an AI suggestion on its own, such as a triage above its desk's threshold.</summary>
public sealed class AISuggestionAutoAppliedEvent(IStringLocalizer<AISuggestionAutoAppliedEvent> stringLocalizer) : AISuggestionEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AISuggestionAutoAppliedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["AI Suggestion Applied By a Rule"];
}
