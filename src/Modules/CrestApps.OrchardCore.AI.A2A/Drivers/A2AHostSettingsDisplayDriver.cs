using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.AI.A2A.Models;
using CrestApps.OrchardCore.AI.A2A.ViewModels;
using CrestApps.OrchardCore.AI.Core;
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

        return Initialize<A2AHostSettingsViewModel>("A2AHostSettings_Edit", model =>
        {
            model.ExposeAllAgents = settings.ExposeAllAgents;
            model.CanExposeAllAgents = canExposeAllAgents;
            model.Agents = (agents ?? [])
                .Where(agent => !string.IsNullOrEmpty(agent.Name))
                .Select(agent => new A2AHostAgentEntry
                {
                    Name = agent.Name,
                    Title = string.IsNullOrWhiteSpace(agent.DisplayText) ? agent.Name : agent.DisplayText,
                    Description = agent.Description,
                    IsSelected = settings.Agents?.Contains(agent.Name, StringComparer.OrdinalIgnoreCase) == true,
                })
                .OrderBy(agent => agent.Title, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }).Location(l => l.Zone("Content", "11").Card(_hostSource, "40"))
        .OnGroup(SettingsGroupId);
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, A2AHostSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, A2APermissions.ManageA2AHostSettings))
        {
            return null;
        }

        var model = new A2AHostSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        settings.Agents = [.. (model.SelectedAgentNames ?? [])
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)];

        // Exposing every agent, including the ones made later, is not limited to what the user picked, so only a user
        // who may pick every AI tool can change it; for anyone else the saved value stays.
        if (await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext.User, AIPermissions.AccessAnyAITool))
        {
            settings.ExposeAllAgents = model.ExposeAllAgents;
        }

        return await EditAsync(site, settings, context);
    }
}
