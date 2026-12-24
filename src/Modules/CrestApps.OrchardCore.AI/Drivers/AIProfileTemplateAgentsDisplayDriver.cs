using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AI.Drivers;

/// <summary>
/// The agent checkboxes on an AI profile template's Capabilities tab. Only the agents the editing user may use are
/// listed, and only those can be ticked; an agent someone else ticked that this user may not use stays as it is.
/// </summary>
internal sealed class AIProfileTemplateAgentsDisplayDriver : DisplayDriver<AIProfileTemplate>
{
    private static readonly LocalizationSource _capabilitiesSource = LocalizationSource.Create<AIProfileTemplateAgentsDisplayDriver>("Capabilities");
    private static readonly LocalizationSource _agentsAndToolsSource = LocalizationSource.Create<AIProfileTemplateAgentsDisplayDriver>("Agents and tools");

    private readonly IAIProfileManager _profileManager;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileTemplateAgentsDisplayDriver"/> class.
    /// </summary>
    /// <param name="profileManager">The profile manager.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIProfileTemplateAgentsDisplayDriver(
        IAIProfileManager profileManager,
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IStringLocalizer<AIProfileTemplateAgentsDisplayDriver> stringLocalizer)
    {
        _profileManager = profileManager;
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> EditAsync(AIProfileTemplate template, BuildEditorContext context)
    {
        var allAgents = await _profileManager.GetAsync(AIProfileType.Agent) ?? [];

        var alwaysAvailableCount = allAgents
            .Count(a => a.GetOrCreate<AgentMetadata>()?.Availability == AgentAvailability.AlwaysAvailable);

        var usableAgents = await GetUsableAgentsAsync(allAgents);

        return Initialize<EditProfileAgentsViewModel>("EditProfileAgents_Edit", model =>
        {
            var metadata = template.GetOrCreate<ProfileTemplateMetadata>();
            var selectedNames = metadata?.AgentNames ?? [];

            model.AlwaysAvailableAgentCount = alwaysAvailableCount;
            model.AgentToolNames = AIAgentToolNames.Of(usableAgents);
            model.Agents = usableAgents.Select(agent => new ToolEntry
            {
                ItemId = agent.Name,
                DisplayText = agent.DisplayText ?? agent.Name,
                Description = agent.Description,
                IsSelected = selectedNames.Contains(agent.Name, StringComparer.OrdinalIgnoreCase),
            }).OrderBy(entry => entry.DisplayText).ToArray();
        }).Location(l => l.Zone("Content", "5").Tab(_capabilitiesSource, "8").Card(_agentsAndToolsSource, "10"))
        .RenderWhen(() => Task.FromResult(template.Source == AITemplateSources.Profile));
    }

    public override async Task<IDisplayResult> UpdateAsync(AIProfileTemplate template, UpdateEditorContext context)
    {
        if (template.Source != AITemplateSources.Profile)
        {
            return null;
        }

        var model = new EditProfileAgentsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var allAgents = await _profileManager.GetAsync(AIProfileType.Agent) ?? [];

        var validAgentNames = GetOnDemandAgents(allAgents)
            .Select(a => a.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var usableAgentNames = (await GetUsableAgentsAsync(allAgents))
            .Select(a => a.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var metadata = template.GetOrCreate<ProfileTemplateMetadata>();

        // An agent the user may not use isn't listed, so it can't be ticked here, and one already ticked stays.
        var selected = model.Agents?.Where(a => a.IsSelected).Select(a => a.ItemId).Where(usableAgentNames.Contains) ?? [];
        var kept = (metadata.AgentNames ?? []).Where(name => validAgentNames.Contains(name) && !usableAgentNames.Contains(name));

        metadata.AgentNames = [.. selected.Concat(kept).Distinct(StringComparer.OrdinalIgnoreCase)];

        template.Put(metadata);

        return await EditAsync(template, context);
    }

    private static IEnumerable<AIProfile> GetOnDemandAgents(IEnumerable<AIProfile> allAgents)
    {
        return allAgents.Where(a => a.GetOrCreate<AgentMetadata>()?.Availability != AgentAvailability.AlwaysAvailable);
    }

    private async Task<List<AIProfile>> GetUsableAgentsAsync(IEnumerable<AIProfile> allAgents)
    {
        var user = _httpContextAccessor.HttpContext?.User;
        var usable = new List<AIProfile>();

        if (user is null)
        {
            return usable;
        }

        foreach (var agent in GetOnDemandAgents(allAgents))
        {
            // The agent's own rule decides who may pick it, as it decides who it is offered to.
            if (await AIAgentPicking.MayPickAsync(_httpContextAccessor.HttpContext.RequestServices, user, agent))
            {
                usable.Add(agent);
            }
        }

        return usable;
    }
}
