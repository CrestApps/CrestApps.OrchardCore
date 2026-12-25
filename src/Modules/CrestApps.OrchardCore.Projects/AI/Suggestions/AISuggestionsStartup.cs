using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.AI.Suggestions.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Invoicing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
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

/// <summary>
/// Project plan draft as an AI tool, for the user who chats.
/// </summary>
[Feature(ProjectsConstants.Features.Projects)]
[RequireFeatures(AISuggestionsConstants.Feature.Area, InvoicingConstants.Features.Estimates, AIFeatureIds.Agent)]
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
        services.AddAISuggestionsAgentTools(AISuggestionTool<ProjectPlanDraftKind>.ToolName(ProjectPlanDraftKind.KindName));
        services.AddCoreAITool<AISuggestionTool<ProjectPlanDraftKind>>(AISuggestionTool<ProjectPlanDraftKind>.ToolName(ProjectPlanDraftKind.KindName))
            .WithTitle(S["Draft a project plan from an estimate"])
            .WithDescription(S["Drafts phases and tasks (with work roles, never people) from an estimate's scope; nothing is created until the user accepts."])
            .WithCategory(S["Projects"])
            .AsWrite().RequirePolicy<AISuggestionToolPolicy<ProjectPlanDraftKind>>().Selectable();
    }
}
