using CrestApps.Core;
using CrestApps.Core.AI.Mcp;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Extensions;
using Microsoft.Extensions.Logging;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Mcp.Services;

/// <summary>
/// Lists the permission to call the tools of each remote MCP connection, the default of a connection's access rule,
/// so a role can be granted one connection on the roles page.
/// </summary>
internal sealed class McpConnectionAccessPermissionsProvider : IPermissionProvider
{
    private readonly ICatalog<McpConnection> _connections;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpConnectionAccessPermissionsProvider"/> class.
    /// </summary>
    /// <param name="connections">The MCP connections.</param>
    /// <param name="logger">The logger.</param>
    public McpConnectionAccessPermissionsProvider(
        ICatalog<McpConnection> connections,
        ILogger<McpConnectionAccessPermissionsProvider> logger)
    {
        _connections = connections;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<IEnumerable<Permission>> GetPermissionsAsync()
    {
        var permissions = new List<Permission>
        {
            AIToolAccessPermissions.AccessAnyMcpConnection,
        };

        try
        {
            foreach (var connection in (await _connections.GetAllAsync())
                .Where(connection => !string.IsNullOrEmpty(connection.ItemId))
                .Where(connection => connection.NeedsOwnPermission(UsesDefaultPermission, _logger))
                .OrderBy(connection => connection.DisplayText, StringComparer.OrdinalIgnoreCase))
            {
                permissions.Add(AIToolAccessPermissions.CreateMcpConnectionPermission(connection.ItemId, connection.DisplayText));
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "An error occurred while listing the MCP connections to generate their permissions.");
        }

        return permissions;
    }

    /// <inheritdoc/>
    public IEnumerable<PermissionStereotype> GetDefaultStereotypes() => [];

    // The connection's own permission is needed while its rule, or the rule of one of its tools, falls back to it: a tool
    // that names its own callers overrides the connection's, and a tool that deletes data is never open to anyone.
    private static bool UsesDefaultPermission(McpConnection connection)
    {
        if (AIToolAccessPermissions.UsesDefaultPermission(connection.CreateConnectionAccessSubject()))
        {
            return true;
        }

        return connection.TryGet<McpConnectionAccessMetadata>(out var access) &&
            access.Tools is { Count: > 0 } tools &&
            tools.Keys.Any(toolName => !string.IsNullOrEmpty(toolName) &&
                AIToolAccessPermissions.UsesDefaultPermission(connection.CreateToolAccessSubject(toolName)));
    }
}
