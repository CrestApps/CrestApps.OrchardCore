using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Orchestration;
using CrestApps.Core.Templates.Services;
using CrestApps.OrchardCore.AI.Agent.Features;
using CrestApps.OrchardCore.AI.Agent.ThemeDesign;

namespace CrestApps.OrchardCore.AI.Agent.SiteBuilding;

/// <summary>
/// Gives every profile that has the agents to build a site what it needs to lead them: the order of the work, and the tool
/// that checks the pages. A profile someone puts together by ticking the agents then builds a site as the template does.
/// </summary>
internal sealed class SiteBuildingOrchestrationHandler : IOrchestrationContextBuilderHandler
{
    /// <summary>
    /// The prompt template with the order of the work. A site can override it like any other.
    /// </summary>
    public const string GuideTemplateId = "site-building-guide";

    private static readonly string[] _toolNames =
    [
        CheckSitePagesTool.TheName,
        GetThemeDesignOverviewTool.TheName,
        ListFeaturesTool.TheName,
        FeaturesSearchTool.TheName,
        GetFeatureTool.TheName,
    ];

    private readonly ITemplateService _templateService;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteBuildingOrchestrationHandler"/> class.
    /// </summary>
    /// <param name="templateService">Renders the prompt templates.</param>
    public SiteBuildingOrchestrationHandler(ITemplateService templateService)
    {
        _templateService = templateService;
    }

    /// <inheritdoc/>
    public Task BuildingAsync(OrchestrationContextBuildingContext context, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <inheritdoc/>
    public async Task BuiltAsync(OrchestrationContextBuiltContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var orchestration = context.OrchestrationContext;
        var completion = orchestration?.CompletionContext;

        // An agent does one job and leads no others.
        if (completion is null ||
            completion.DisableTools ||
            orchestration.DisableTools ||
            AIInvocationScope.Current?.AgentInvocationDepth > 0 ||
            !SiteBuilderAgents.CanBuildSite(completion.AgentNames))
        {
            return;
        }

        // A tool whose feature is off is left out of the chat, and so is one the person may not use.
        completion.ToolNames = [.. (completion.ToolNames ?? []).Union(_toolNames, StringComparer.OrdinalIgnoreCase)];
        orchestration.MustIncludeTools.AddRange(_toolNames.Except(orchestration.MustIncludeTools, StringComparer.OrdinalIgnoreCase).ToArray());

        var guide = await _templateService.RenderAsync(GuideTemplateId, cancellationToken: cancellationToken);

        if (!string.IsNullOrWhiteSpace(guide))
        {
            orchestration.SystemMessageBuilder.AppendLine();
            orchestration.SystemMessageBuilder.AppendLine();
            orchestration.SystemMessageBuilder.Append(guide);
        }
    }
}
