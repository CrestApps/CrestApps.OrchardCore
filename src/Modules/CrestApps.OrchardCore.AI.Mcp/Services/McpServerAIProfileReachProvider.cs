using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core.Services;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.AI.Mcp.Services;

/// <summary>
/// An agent the MCP server exposes as a tool is in front of every MCP client the server lets in: anyone when the server
/// has no authentication, and the clients that hold the settings key with API key authentication. With OpenID, the
/// callers are people with an access token, so it is not counted.
/// </summary>
internal sealed class McpServerAIProfileReachProvider : IAIProfileReachProvider
{
    private readonly IOptionsMonitor<McpServerOptions> _options;

    public McpServerAIProfileReachProvider(IOptionsMonitor<McpServerOptions> options)
    {
        _options = options;
    }

    public Task<IReadOnlyList<string>> GetReachAsync(AIProfile profile, CancellationToken cancellationToken = default)
    {
        var options = _options.CurrentValue;

        if (profile?.Type != AIProfileType.Agent ||
            string.IsNullOrEmpty(profile.Name) ||
            !(options.ExposeAllAgents ? !profile.IsSystemAgent() : options.Agents?.Contains(profile.Name, StringComparer.OrdinalIgnoreCase) == true))
        {
            return Task.FromResult<IReadOnlyList<string>>([]);
        }

        IReadOnlyList<string> reasons = options.AuthenticationType switch
        {
            McpServerAuthenticationType.None => ["the MCP server exposes it to anyone, without authentication"],
            McpServerAuthenticationType.ApiKey => ["the MCP server exposes it to the clients that hold its settings key"],
            _ => [],
        };

        return Task.FromResult(reasons);
    }
}
