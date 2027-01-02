using OrchardCore.Workflows.Display;

namespace CrestApps.OrchardCore.AI.Suggestions.Workflows;

/// <summary>
/// Shows an AI suggestion event, which has no settings.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class AISuggestionEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : AISuggestionEventActivity
{
}
