using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Conversations;
using OrchardCore;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Services;

/// <summary>
/// Lists <c>Access any AI agent</c> and an <c>Access AI agent - {name}</c> permission for every agent that can be ticked
/// on the Capabilities tab, so an admin decides per role which agents it may use. An agent set to Always available is
/// not ticked anywhere, so it has no permission of its own and runs for everyone.
/// </summary>
internal sealed class AIAgentPermissionProvider : IPermissionProvider
{
    private static readonly IEnumerable<Permission> _allPermissions =
    [
        AIPermissions.AccessAnyAIAgent,
    ];

    private readonly IAIProfileManager _profileManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentPermissionProvider"/> class.
    /// </summary>
    /// <param name="profileManager">The profile manager.</param>
    public AIAgentPermissionProvider(IAIProfileManager profileManager)
    {
        _profileManager = profileManager;
    }

    /// <inheritdoc/>
    public async Task<IEnumerable<Permission>> GetPermissionsAsync()
    {
        var permissions = new List<Permission>(_allPermissions);
        var agents = await _profileManager.GetAsync(AIProfileType.Agent) ?? [];

        foreach (var agent in agents
            // Every agent whose rule falls back to its own permission, always-available agents too. An agent whose rule
            // names other permissions, or opens it to more callers, needs none. System agents are never offered as tools.
            .Where(agent => !string.IsNullOrEmpty(agent.Name) && !agent.IsSystemAgent() && !AIProfileVersionCopy.IsCopy(agent))
            .Where(agent => AIToolAccessPermissions.UsesDefaultPermission(AIToolAccessSubject.ForAgentProfile(agent)))
            .OrderBy(agent => agent.DisplayText ?? agent.Name, StringComparer.OrdinalIgnoreCase))
        {
            permissions.Add(AIPermissions.CreateAIAgentPermission(agent.Name, agent.DisplayText));
        }

        return permissions;
    }

    /// <inheritdoc/>
    public IEnumerable<PermissionStereotype> GetDefaultStereotypes() =>
    [
        new PermissionStereotype
        {
            Name = OrchardCoreConstants.Roles.Administrator,
            Permissions = _allPermissions,
        },
    ];
}
