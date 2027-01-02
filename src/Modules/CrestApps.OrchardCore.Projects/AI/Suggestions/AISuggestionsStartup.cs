using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Invoicing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Projects.AI.Suggestions;

/// <summary>
/// Project plan draft in AI Suggestions: phases and tasks from an estimate's scope.
/// </summary>
[Feature(ProjectsConstants.Features.Projects)]
[RequireFeatures(AISuggestionsConstants.Feature.Area, InvoicingConstants.Features.Estimates)]
public sealed class AISuggestionsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddAISuggestionKind<ProjectPlanDraftKind>();
}
