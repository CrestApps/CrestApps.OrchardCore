using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.AI.Suggestions.Core.Services;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Insights;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.BackgroundTasks;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics;

/// <summary>
/// The AI explanation of an insight card as an AI tool, for the user who chats.
/// </summary>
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
        var name = AISuggestionTool<ProfessionalServicesInsightExplanationKind>.ToolName(ProfessionalServicesInsightExplanationKind.KindName);

        // The tool joins the AI Suggestions Agent only while this module is on.
        services.AddAISuggestionsAgentTools(name);
        services.AddCoreAITool<AISuggestionTool<ProfessionalServicesInsightExplanationKind>>(name)
            .WithTitle(S["Explain a professional services insight"])
            .WithDescription(S["Drafts an explanation and a next step for a ticket volume spike or an agreement at risk; the card shows it once the user accepts it."])
            .WithCategory(S["Professional Services"])
            .AsWrite().RequirePolicy<AISuggestionToolPolicy<ProfessionalServicesInsightExplanationKind>>().Selectable();
    }
}
