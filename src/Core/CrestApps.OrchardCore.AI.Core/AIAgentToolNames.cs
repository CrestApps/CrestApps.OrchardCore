using CrestApps.Core;
using CrestApps.Core.AI.Models;

namespace CrestApps.OrchardCore.AI.Core;

/// <summary>
/// The tools each agent carries, by agent name. An editor that lists agents and tools on one page uses them to hide the
/// tools of the agents ticked on it: a ticked agent already brings those tools, so they aren't picked again.
/// </summary>
public static class AIAgentToolNames
{
    /// <summary>
    /// Gets the names of the tools each agent carries: the tools of features that are on, as the agent runs with them.
    /// </summary>
    /// <param name="agents">The agents.</param>
    /// <returns>The tool names of each agent, by agent name, ignoring case; an agent without tools has none.</returns>
    public static Dictionary<string, string[]> Of(IEnumerable<AIProfile> agents)
    {
        var toolNames = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

        foreach (var agent in agents ?? [])
        {
            if (string.IsNullOrEmpty(agent?.Name))
            {
                continue;
            }

            toolNames[agent.Name] = agent.TryGet<FunctionInvocationMetadata>(out var tools) && tools?.Names is { } names
                ? names
                : [];
        }

        return toolNames;
    }
}
