using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Agents;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.AI.Services;

/// <summary>
/// Lists the specialist agents the enabled features add (<see cref="AIAgentOptions"/>) as On demand agent profiles, so
/// they appear unchecked on the Capabilities tab and run only where someone ticks them. An agent carries only the tools
/// that are registered, so a tool whose feature is off is left out, and an agent with none of its tools is not listed.
/// A stored profile with the same name takes precedence, as for every provided profile.
/// </summary>
internal sealed class FeatureAIAgentProvider : IAIProfileProvider
{
    /// <summary>
    /// The prefix of the item id of every feature agent, which tells it apart from a stored profile of the same name.
    /// </summary>
    public const string ItemIdPrefix = "feature-agent-";

    /// <summary>
    /// The source of every feature agent.
    /// </summary>
    public const string Source = "Feature";

    private readonly AIAgentOptions _agentOptions;
    private readonly AIToolDefinitionOptions _toolDefinitions;

    private IReadOnlyList<AIProfile> _agents;

    /// <summary>
    /// Initializes a new instance of the <see cref="FeatureAIAgentProvider"/> class.
    /// </summary>
    /// <param name="agentOptions">The agents the enabled features add.</param>
    /// <param name="toolDefinitions">The registered tools.</param>
    public FeatureAIAgentProvider(
        IOptions<AIAgentOptions> agentOptions,
        IOptions<AIToolDefinitionOptions> toolDefinitions)
    {
        _agentOptions = agentOptions.Value;
        _toolDefinitions = toolDefinitions.Value;
    }

    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<AIProfile>> GetProfilesAsync(AIProfileType type, CancellationToken cancellationToken = default)
    {
        if (type != AIProfileType.Agent)
        {
            return ValueTask.FromResult<IReadOnlyList<AIProfile>>([]);
        }

        _agents ??= BuildAgents();

        return ValueTask.FromResult(_agents);
    }

    /// <summary>
    /// Gets the names of the agent's tools that are registered, in the agent's order, at most
    /// <see cref="AIAgentDefinition.MaxToolCount"/>.
    /// </summary>
    /// <param name="definition">The agent.</param>
    /// <param name="toolDefinitions">The registered tools.</param>
    /// <returns>The names of the registered tools.</returns>
    internal static string[] GetRegisteredToolNames(AIAgentDefinition definition, AIToolDefinitionOptions toolDefinitions)
    {
        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var toolName in definition.ToolNames)
        {
            if (string.IsNullOrWhiteSpace(toolName) || !toolDefinitions.TryGetTool(toolName, out _))
            {
                continue;
            }

            var resolvedName = toolDefinitions.ResolveToolName(toolName) ?? toolName;

            if (seen.Add(resolvedName))
            {
                names.Add(resolvedName);
            }
        }

        return [.. names.Take(AIAgentDefinition.MaxToolCount)];
    }

    /// <summary>
    /// Whether a registered tool is one of the agent's supporting tools, by its name or one of its aliases.
    /// </summary>
    /// <param name="definition">The agent.</param>
    /// <param name="toolName">The registered name of the tool.</param>
    /// <param name="toolDefinitions">The registered tools.</param>
    /// <returns><see langword="true"/> when the tool only supports the agent.</returns>
    internal static bool IsSupportingTool(AIAgentDefinition definition, string toolName, AIToolDefinitionOptions toolDefinitions)
    {
        return definition.SupportingToolNames.Any(supporting =>
            string.Equals(supporting, toolName, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(toolDefinitions.ResolveToolName(supporting), toolName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Builds the agent's system message: its own instructions and the rules every feature agent follows.
    /// </summary>
    /// <param name="definition">The agent.</param>
    /// <returns>The system message.</returns>
    internal static string BuildSystemMessage(AIAgentDefinition definition)
    {
        var displayText = string.IsNullOrWhiteSpace(definition.DisplayText) ? definition.Name : definition.DisplayText;

        return $"""
            You are the {displayText}, a specialist agent of this site's assistant. The assistant hands you one job at a time. Do it with your tools, then report back to the assistant.

            {definition.Instructions?.Trim()}

            How you work:
            - Look things up with your tools before you change them, and use the ids they return. Never guess an id or a name.
            - Do only what the job asks. When it leaves out something you need and your tools can't find it, say what is missing instead of guessing.
            - When part of the job needs a tool you don't have, say that this part isn't available on this site, maybe because its feature is turned off. Don't say you couldn't retrieve it.
            - Some tools ask the person for approval before they run. When a tool says you are not allowed, or that nothing was changed, report that as it is and don't look for a way around it.
            - When you are done, say what you changed or found, with names and ids, in a few plain sentences. Never say something was done when a tool said it wasn't.
            """;
    }

    private List<AIProfile> BuildAgents()
    {
        var agents = new List<AIProfile>();

        foreach (var definition in _agentOptions.Agents.Values.OrderBy(agent => agent.Name, StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(definition.Description))
            {
                continue;
            }

            var toolNames = GetRegisteredToolNames(definition, _toolDefinitions);

            // An agent is listed for its own tools: supporting tools alone, such as a content search other agents also
            // carry, don't make an agent whose features are off appear.
            if (!toolNames.Any(toolName => !IsSupportingTool(definition, toolName, _toolDefinitions)))
            {
                continue;
            }

            var profile = new AIProfile
            {
                ItemId = ItemIdPrefix + definition.Name,
                Name = definition.Name,
                DisplayText = string.IsNullOrWhiteSpace(definition.DisplayText) ? definition.Name : definition.DisplayText,
                Type = AIProfileType.Agent,
                Source = Source,
                Description = definition.Description,
            };

            profile.Put(new AgentMetadata
            {
                Availability = AgentAvailability.OnDemand,
                AllowToolInvocation = true,
            });

            profile.Put(new FunctionInvocationMetadata
            {
                Names = toolNames,
            });

            profile.Put(new AIProfileMetadata
            {
                SystemMessage = BuildSystemMessage(definition),
            });

            agents.Add(profile);
        }

        return agents;
    }
}
