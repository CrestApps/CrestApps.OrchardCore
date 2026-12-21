using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.AI.Chat.Interactions.ViewModels;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AI.Chat.Interactions.Drivers;

/// <summary>
/// The agent checkboxes of a chat interaction. Only the agents the user may use are listed, and only those can be
/// ticked; an agent ticked earlier that the user may no longer use stays saved but doesn't run for them.
/// </summary>
internal sealed class ChatInteractionAgentsDisplayDriver : DisplayDriver<ChatInteraction>
{
    private static readonly LocalizationSource _capabilitiesSource = LocalizationSource.Create<ChatInteractionAgentsDisplayDriver>("Capabilities");
    private static readonly LocalizationSource _agentsAndToolsSource = LocalizationSource.Create<ChatInteractionAgentsDisplayDriver>("Agents and tools");

    private readonly IAIProfileManager _profileManager;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChatInteractionAgentsDisplayDriver"/> class.
    /// </summary>
    /// <param name="profileManager">The profile manager.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ChatInteractionAgentsDisplayDriver(
        IAIProfileManager profileManager,
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IStringLocalizer<ChatInteractionAgentsDisplayDriver> stringLocalizer)
    {
        _profileManager = profileManager;
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> EditAsync(ChatInteraction interaction, BuildEditorContext context)
    {
        var allAgents = await _profileManager.GetAsync(AIProfileType.Agent) ?? [];

        var alwaysAvailableCount = allAgents
            .Count(a => a.GetOrCreate<AgentMetadata>()?.Availability == AgentAvailability.AlwaysAvailable);

        var usableAgents = await GetUsableAgentsAsync(allAgents);

        return Initialize<EditChatInteractionAgentsViewModel>("ChatInteractionAgents_Edit", model =>
        {
            model.AlwaysAvailableAgentCount = alwaysAvailableCount;
            model.AgentToolNames = AIAgentToolNames.Of(usableAgents);
            model.Agents = usableAgents.Select(agent => new ToolEntry
            {
                ItemId = agent.Name,
                DisplayText = agent.DisplayText ?? agent.Name,
                Description = agent.Description,
                IsSelected = interaction.AgentNames?.Contains(agent.Name, StringComparer.OrdinalIgnoreCase) ?? false,
            }).OrderBy(entry => entry.DisplayText).ToArray();
        }).Location(l => l.Zone("Parameters", "5").Tab(_capabilitiesSource, "3").Card(_agentsAndToolsSource, "10"));
    }

    public override async Task<IDisplayResult> UpdateAsync(ChatInteraction interaction, UpdateEditorContext context)
    {
        var model = new EditChatInteractionAgentsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var allAgents = await _profileManager.GetAsync(AIProfileType.Agent) ?? [];

        var validAgentNames = GetOnDemandAgents(allAgents)
            .Select(a => a.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var usableAgentNames = (await GetUsableAgentsAsync(allAgents))
            .Select(a => a.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // An agent the user may not use isn't listed, so it can't be ticked here, and one already ticked stays.
        var selected = model.Agents?.Where(a => a.IsSelected).Select(a => a.ItemId).Where(usableAgentNames.Contains) ?? [];
        var kept = (interaction.AgentNames ?? []).Where(name => validAgentNames.Contains(name) && !usableAgentNames.Contains(name));

        interaction.AgentNames = [.. selected.Concat(kept).Distinct(StringComparer.OrdinalIgnoreCase)];

        return await EditAsync(interaction, context);
    }

    private static IEnumerable<AIProfile> GetOnDemandAgents(IEnumerable<AIProfile> allAgents)
    {
        return allAgents
            .Where(a => !string.IsNullOrEmpty(a.Description))
            .Where(a => a.GetOrCreate<AgentMetadata>()?.Availability != AgentAvailability.AlwaysAvailable);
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
