using CrestApps.Core.AI.A2A;
using CrestApps.Core.AI.A2A.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Extensions;
using Microsoft.Extensions.Logging;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.A2A.Services;

/// <summary>
/// Lists the permission to call the remote agents of each A2A connection, the default of a connection's access rule,
/// so a role can be granted one connection on the roles page.
/// </summary>
internal sealed class A2AConnectionAccessPermissionsProvider : IPermissionProvider
{
    private readonly ICatalog<A2AConnection> _connections;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="A2AConnectionAccessPermissionsProvider"/> class.
    /// </summary>
    /// <param name="connections">The A2A connections.</param>
    /// <param name="logger">The logger.</param>
    public A2AConnectionAccessPermissionsProvider(
        ICatalog<A2AConnection> connections,
        ILogger<A2AConnectionAccessPermissionsProvider> logger)
    {
        _connections = connections;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<IEnumerable<Permission>> GetPermissionsAsync()
    {
        var permissions = new List<Permission>
        {
            AIToolAccessPermissions.AccessAnyA2AConnection,
        };

        try
        {
            foreach (var connection in (await _connections.GetAllAsync())
                .Where(connection => !string.IsNullOrEmpty(connection.ItemId))
                // A connection whose rule names other permissions, or opens it to more callers, needs none of its own.
                .Where(connection => connection.NeedsOwnPermission(connection => AIToolAccessPermissions.UsesDefaultPermission(connection.CreateAccessSubject(connection.DisplayText ?? connection.ItemId)), _logger))
                .OrderBy(connection => connection.DisplayText, StringComparer.OrdinalIgnoreCase))
            {
                permissions.Add(AIToolAccessPermissions.CreateA2AConnectionPermission(connection.ItemId, connection.DisplayText));
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "An error occurred while listing the A2A connections to generate their permissions.");
        }

        return permissions;
    }

    /// <inheritdoc/>
    public IEnumerable<PermissionStereotype> GetDefaultStereotypes() => [];
}
