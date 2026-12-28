using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// Works out whether callers who are not signed in can reach an AI profile, and which of its tools are not safe for them.
/// </summary>
public static class AIProfileReach
{
    private const string McpMetadataName = "AIProfileMcpMetadata";

    private const string A2AMetadataName = "AIProfileA2AMetadata";

    /// <summary>
    /// Gets the ways callers who are not signed in can reach a profile, from every registered
    /// <see cref="IAIProfileReachProvider"/>.
    /// </summary>
    /// <param name="services">The services of the request.</param>
    /// <param name="profile">The profile as it is, or as it will be saved.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A phrase per way in; empty when only signed-in callers with a permission can reach it.</returns>
    public static async Task<List<string>> GetUntrustedReachAsync(IServiceProvider services, AIProfile profile, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(profile);

        var reasons = new List<string>();

        foreach (var provider in services.GetServices<IAIProfileReachProvider>())
        {
            foreach (var reason in await provider.GetReachAsync(profile, cancellationToken) ?? [])
            {
                if (!string.IsNullOrWhiteSpace(reason) && !reasons.Contains(reason, StringComparer.Ordinal))
                {
                    reasons.Add(reason);
                }
            }
        }

        return reasons;
    }

    /// <summary>
    /// Gets the tools and tool instances of a profile that are not marked safe for callers who are not signed in. A tool
    /// instance declares no rule, so none is.
    /// </summary>
    /// <param name="profile">The profile.</param>
    /// <param name="toolDefinitions">The registered tools.</param>
    /// <returns>A phrase per item, such as "the tool 'disableSiteFeature'"; empty when every one is safe.</returns>
    public static List<string> GetNotSafeForVisitors(AIProfile profile, AIToolDefinitionOptions toolDefinitions)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var items = new List<string>();

        if (profile.TryGet<FunctionInvocationMetadata>(out var functions) && functions.Names is { Length: > 0 } names)
        {
            items.AddRange(names
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Select(name => toolDefinitions is null ? name : toolDefinitions.ResolveToolName(name))
                // Without the registered tools, nothing is known to be safe.
                .Where(name => !toolDefinitions.IsSafeForVisitors(name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.OrdinalIgnoreCase)
                .Select(name => $"the tool '{name}'"));
        }

        if (profile.TryGet<AIToolInstanceMetadata>(out var instances) && instances.ToolInstanceNames is { Length: > 0 } instanceNames)
        {
            items.AddRange(instanceNames
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.OrdinalIgnoreCase)
                .Select(name => $"the tool instance '{name}'"));
        }

        // A connection hands the model every tool of an outside server or agent, with the connection's credentials.
        items.AddRange(ReadConnectionIds(profile, McpMetadataName).Select(id => $"the MCP connection '{id}'"));
        items.AddRange(ReadConnectionIds(profile, A2AMetadataName).Select(id => $"the A2A connection '{id}'"));

        return items;
    }

    /// <summary>
    /// Gets what a profile gives its model that is not safe for visitors, as <see cref="GetNotSafeForVisitors"/> does,
    /// plus what its agents give theirs: an agent runs its own tools, instances and connections for whoever reaches the
    /// profile that calls it, and so do the agents it calls.
    /// </summary>
    /// <param name="services">The services, which give the registered tools and the agents.</param>
    /// <param name="profile">The profile.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A phrase per item, such as "the tool 'x'" or "the agent 'y', which uses the tool 'x'".</returns>
    public static async Task<List<string>> GetNotSafeForVisitorsAsync(IServiceProvider services, AIProfile profile, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(profile);

        var toolDefinitions = services.GetService<IOptions<AIToolDefinitionOptions>>()?.Value;
        var profileManager = services.GetService<IAIProfileManager>();
        var items = GetNotSafeForVisitors(profile, toolDefinitions);

        if (profileManager is null)
        {
            return items;
        }

        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { profile.Name ?? string.Empty };
        var pending = new Queue<string>(profile.TryGet<AgentInvocationMetadata>(out var agents) ? agents.Names ?? [] : []);

        while (pending.Count > 0)
        {
            var agentName = pending.Dequeue();

            if (string.IsNullOrWhiteSpace(agentName) || !visited.Add(agentName))
            {
                continue;
            }

            var agent = await profileManager.FindProfileOrAgentByNameAsync(agentName, cancellationToken);

            if (agent is null)
            {
                continue;
            }

            items.AddRange(GetNotSafeForVisitors(agent, toolDefinitions).Select(item => $"the agent '{agentName}', which uses {item}"));

            foreach (var name in agent.TryGet<AgentInvocationMetadata>(out var nested) ? nested.Names ?? [] : [])
            {
                pending.Enqueue(name);
            }
        }

        return items;
    }

    private static string[] ReadConnectionIds(AIProfile profile, string name)
    {
        if (profile.Properties is null || !profile.Properties.TryGetValue(name, out var value) || value is null)
        {
            return [];
        }

        var node = value as JsonNode ?? JsonSerializer.SerializeToNode(value, ExtensibleEntityExtensions.JsonSerializerOptions);

        if (node is not JsonObject json || json["ConnectionIds"] is not JsonArray ids)
        {
            return [];
        }

        return ids
            .Select(id => id?.GetValueKind() == JsonValueKind.String ? id.GetValue<string>() : null)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}
