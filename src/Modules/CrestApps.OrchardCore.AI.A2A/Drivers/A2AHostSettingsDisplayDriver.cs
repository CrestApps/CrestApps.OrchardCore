using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.AI.A2A.Models;
using CrestApps.OrchardCore.AI.A2A.ViewModels;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.AccessChanges;
using CrestApps.OrchardCore.AI.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.A2A.Drivers;

/// <summary>
/// Edits the agents the A2A host exposes, on the AI settings page.
/// </summary>
public sealed class A2AHostSettingsDisplayDriver : SiteDisplayDriver<A2AHostSettings>
{
    private static readonly LocalizationSource _hostSource = LocalizationSource.Create<A2AHostSettingsDisplayDriver>("A2A host");

    private readonly IAIProfileManager _profileManager;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;

    protected override string SettingsGroupId => AIConstants.AISettingsGroupId;

    /// <summary>
    /// Initializes a new instance of the <see cref="A2AHostSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="profileManager">Lists the agent profiles.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    public A2AHostSettingsDisplayDriver(
        IAIProfileManager profileManager,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor)
    {
        _profileManager = profileManager;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> EditAsync(ISite site, A2AHostSettings settings, BuildEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, A2APermissions.ManageA2AHostSettings))
        {
            return null;
        }

        var canExposeAllAgents = await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext.User, AIPermissions.AccessAnyAITool);
        var agents = await _profileManager.GetAsync(AIProfileType.Agent);
        var usable = await GetUsableAgentNamesAsync(agents);

        return Initialize<A2AHostSettingsViewModel>("A2AHostSettings_Edit", model =>
        {
            model.ExposeAllAgents = settings.ExposeAllAgents;
            model.CanExposeAllAgents = canExposeAllAgents;

            // Whoever posts the editor back as it is, such as a tool that changes another field, keeps the exposed agents.
            model.SelectedAgentNames = [.. settings.Agents ?? []];

            // An agent the user may not chat with is listed only when it is exposed already, so nobody learns of another one.
            model.Agents = (agents ?? [])
                .Where(agent => !string.IsNullOrEmpty(agent.Name))
                .Where(agent => usable.Contains(agent.Name) || settings.Agents?.Contains(agent.Name, StringComparer.OrdinalIgnoreCase) == true)
                .Select(agent => new A2AHostAgentEntry
                {
                    Name = agent.Name,
                    Title = string.IsNullOrWhiteSpace(agent.DisplayText) ? agent.Name : agent.DisplayText,
                    Description = agent.Description,
                    IsSelected = settings.Agents?.Contains(agent.Name, StringComparer.OrdinalIgnoreCase) == true,
                    IsLocked = !usable.Contains(agent.Name),
                })
                .OrderBy(agent => agent.Title, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }).Location(l => l.Zone("Content", "11").Card(_hostSource, "40"))
        .OnGroup(SettingsGroupId);
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, A2AHostSettings settings, UpdateEditorContext context)
    {
        var accessBefore = GetAccessSettings(settings);

        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, A2APermissions.ManageA2AHostSettings))
        {
            return null;
        }

        var model = new A2AHostSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        // A user exposes or hides only agents that exist and that they may chat with: a tampered post adds nothing, and
        // the agents someone with more access exposed stay.
        var agents = await _profileManager.GetAsync(AIProfileType.Agent);
        var usable = await GetUsableAgentNamesAsync(agents);

        settings.Agents = [.. AIToolPicker.Merge(
            (model.SelectedAgentNames ?? []).Where(name => !string.IsNullOrWhiteSpace(name)).Select(name => name.Trim()),
            settings.Agents,
            usable,
            (agents ?? []).Select(agent => agent.Name).Where(name => !string.IsNullOrEmpty(name)))];

        // Exposing every agent, including the ones made later, is not limited to what the user picked, so only a user
        // who may pick every AI tool can change it; for anyone else the saved value stays.
        if (await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext.User, AIPermissions.AccessAnyAITool))
        {
            settings.ExposeAllAgents = model.ExposeAllAgents;
        }

        await AIToolAccessSettingsChanges.RecordAsync(_httpContextAccessor, AIToolAccessSettingsChanges.SettingsResourceType, "A2AHost", "A2A host", accessBefore, GetAccessSettings(settings), context.Updater.ModelState);

        return await EditAsync(site, settings, context);
    }

    // The agents the host exposes, for the record of access changes.
    internal static IReadOnlyDictionary<string, AIToolAccessSnapshot> GetAccessSettings(A2AHostSettings settings)
        => AIToolAccessSettingsChanges.Build(
            ("expose all agents", AIToolAccessSettingsChanges.ForSwitch(settings.ExposeAllAgents)),
            ("agents", AIToolAccessSettingsChanges.ForList(settings.Agents)));

    private async Task<HashSet<string>> GetUsableAgentNamesAsync(IEnumerable<AIProfile> agents)
    {
        var user = _httpContextAccessor.HttpContext?.User;
        var usable = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var agent in agents ?? [])
        {
            if (await AIAgentPicking.MayPickAsync(_httpContextAccessor.HttpContext.RequestServices, user, agent))
            {
                usable.Add(agent.Name);
            }
        }

        return usable;
    }
}
