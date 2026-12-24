using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Mcp.Core;
using CrestApps.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.AI.Mcp.Services;

/// <summary>
/// Lets only someone who may manage MCP connections add an MCP connection to an AI profile, or remove one, through the
/// profiles API, the profile tools or the Profile Builder. A connection carries the credentials of an outside system, so
/// attaching it hands the profile what that system lets the connection do.
/// </summary>
internal sealed class McpConnectionProfileAccessCheck : IAIProfileCapabilityAccessCheck
{
    public const string ConnectionsKey = "mcpConnections";

    private readonly IAuthorizationService _authorizationService;
    private readonly ICatalog<McpConnection> _connections;

    internal readonly IStringLocalizer S;

    public McpConnectionProfileAccessCheck(
        IAuthorizationService authorizationService,
        ICatalog<McpConnection> connections,
        IStringLocalizer<McpConnectionProfileAccessCheck> stringLocalizer)
    {
        _authorizationService = authorizationService;
        _connections = connections;
        S = stringLocalizer;
    }

    /// <summary>
    /// Whether a user may add or remove these connections, and so see which ones exist.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may manage them.</returns>
    public async Task<bool> MayManageAsync(ClaimsPrincipal user)
        => user is not null && await _authorizationService.AuthorizeAsync(user, McpPermissions.ManageMcpConnections);

    public async ValueTask CheckAsync(AIProfileCapabilityAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var before = context.Current?.GetOrCreate<AIProfileMcpMetadata>().ConnectionIds;
        var after = context.Changed.GetOrCreate<AIProfileMcpMetadata>().ConnectionIds;
        var mayManage = await MayManageAsync(context.User);
        var refused = AIProfileCapabilityAccessContext.GetRefused(before, after, mayManage ? (before ?? []).Concat(after ?? []) : []);

        if (refused.Length > 0)
        {
            // A connection already on the profile is named by its title, with the ID an API caller sends; any other ID
            // is echoed as sent, so a caller who may not manage connections learns nothing of one they guessed.
            var onProfile = new HashSet<string>(before ?? [], StringComparer.OrdinalIgnoreCase);
            var titles = (await _connections.GetAsync(refused.Where(onProfile.Contains), cancellationToken) ?? [])
                .Where(connection => connection is not null)
                .ToDictionary(connection => connection.ItemId, connection => connection.DisplayText, StringComparer.OrdinalIgnoreCase);
            var names = refused.Select(id => AIProfileCapabilityAccessContext.Describe(id, titles.GetValueOrDefault(id)));

            context.Errors[ConnectionsKey] = [S["These MCP connections can't be added or removed with your access: {0}.", string.Join(", ", names)].Value];
        }
    }
}
