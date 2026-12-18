using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.AI.Suggestions.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Timeline;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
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

/// <summary>
/// The replies and notes a person wrote, as the activity their time is suggested from.
/// </summary>
[Feature(TimeTrackerConstants.Features.TimeTracker)]
[RequireFeatures(AISuggestionsConstants.Feature.Area, TimelineConstants.Features.Timeline)]
public sealed class AISuggestionsTimelineStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddTimeActivitySource<TimelineTimeActivitySource>();
}

/// <summary>
/// Time entry suggestions as an AI tool, for the user who chats.
/// </summary>
[Feature(TimeTrackerConstants.Features.TimeTracker)]
[RequireFeatures(AISuggestionsConstants.Feature.Area, AIFeatureIds.Agent)]
public sealed class AISuggestionToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AISuggestionToolsStartup"/> class.
    /// </summary>
    public AISuggestionToolsStartup(IStringLocalizer<AISuggestionToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        // The tool joins the AI Suggestions Agent only while this module is on.
        services.AddAISuggestionsAgentTools(AISuggestionTool<TimeEntrySuggestionKind>.ToolName(TimeEntrySuggestionKind.KindName));
        services.AddCoreAITool<AISuggestionTool<TimeEntrySuggestionKind>>(AISuggestionTool<TimeEntrySuggestionKind>.ToolName(TimeEntrySuggestionKind.KindName))
            .WithTitle(S["Suggest my time entries"])
            .WithDescription(S["Suggests the user's own time entries for a day from the work they did; nothing is logged until they accept."])
            .WithCategory(S["Time tracker"])
            .AsWrite().RequirePolicy<AISuggestionToolPolicy<TimeEntrySuggestionKind>>().Selectable();
    }
}
