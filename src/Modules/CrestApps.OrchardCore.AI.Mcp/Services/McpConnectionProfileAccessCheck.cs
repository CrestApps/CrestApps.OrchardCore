using CrestApps.Core;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Mcp.Core;
using Microsoft.AspNetCore.Authorization;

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

    public McpConnectionProfileAccessCheck(IAuthorizationService authorizationService)
    {
        _authorizationService = authorizationService;
    }

    public async ValueTask CheckAsync(AIProfileCapabilityAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var before = context.Current?.GetOrCreate<AIProfileMcpMetadata>().ConnectionIds;
        var after = context.Changed.GetOrCreate<AIProfileMcpMetadata>().ConnectionIds;
        var mayManage = context.User is not null && await _authorizationService.AuthorizeAsync(context.User, McpPermissions.ManageMcpConnections);
        var refused = AIProfileCapabilityAccessContext.GetRefused(before, after, mayManage ? (before ?? []).Concat(after ?? []) : []);

        if (refused.Length > 0)
        {
            context.Errors[ConnectionsKey] = [$"These MCP connections can't be added or removed with your access: {string.Join(", ", refused)}."];
        }
    }
}
