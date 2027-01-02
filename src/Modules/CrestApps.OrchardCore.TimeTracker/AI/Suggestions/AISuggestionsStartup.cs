using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TimeTracker.AI.Suggestions;

/// <summary>
/// Time entry suggestions in AI Suggestions.
/// </summary>
[Feature(TimeTrackerConstants.Features.TimeTracker)]
[RequireFeatures(AISuggestionsConstants.Feature.Area)]
public sealed class AISuggestionsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddAISuggestionKind<TimeEntrySuggestionKind>();
}
