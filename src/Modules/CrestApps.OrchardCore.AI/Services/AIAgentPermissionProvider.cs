using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.AI.Core.Extensions;
using Microsoft.Extensions.Logging;
using OrchardCore;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Services;

/// <summary>
/// Lists <c>Access any AI agent</c> and an <c>Access AI agent - {name}</c> permission for every agent whose rule falls
/// back to its own permission, so an admin decides per role which agents it may use. An agent whose rule names other
/// permissions, or opens it to more callers as those of the built-in document agents do, has no permission of its own.
/// </summary>
internal sealed class AIAgentPermissionProvider : IPermissionProvider
{
    private static readonly IEnumerable<Permission> _allPermissions =
    [
        AIPermissions.AccessAnyAIAgent,
    ];

    private readonly IAIProfileManager _profileManager;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentPermissionProvider"/> class.
    /// </summary>
    /// <param name="profileManager">The profile manager.</param>
    /// <param name="logger">The logger.</param>
    public AIAgentPermissionProvider(
        IAIProfileManager profileManager,
        ILogger<AIAgentPermissionProvider> logger)
    {
        _profileManager = profileManager;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<IEnumerable<Permission>> GetPermissionsAsync()
    {
        var permissions = new List<Permission>(_allPermissions);
        var agents = await _profileManager.GetAsync(AIProfileType.Agent) ?? [];

        foreach (var agent in agents
            // Always-available and system agents too: they are offered as tools, so one left on the default rule could
            // otherwise be granted to nobody but the holders of the permission to use any agent.
            .Where(agent => !string.IsNullOrEmpty(agent.Name) && !AIProfileVersionCopy.IsCopy(agent))
            .Where(agent => agent.NeedsOwnPermission(agent => AIToolAccessPermissions.UsesDefaultPermission(AIToolAccessSubject.ForAgentProfile(agent)), _logger))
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
