using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.Timeline;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TimeTracker.AI.Suggestions;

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
