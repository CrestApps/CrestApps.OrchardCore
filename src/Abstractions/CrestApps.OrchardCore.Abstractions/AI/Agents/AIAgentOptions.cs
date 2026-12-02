namespace CrestApps.OrchardCore.AI.Agents;

/// <summary>
/// The specialist AI agents the enabled features add, by name.
/// </summary>
public sealed class AIAgentOptions
{
    private readonly Dictionary<string, AIAgentDefinition> _agents = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the agents by name.
    /// </summary>
    public IReadOnlyDictionary<string, AIAgentDefinition> Agents => _agents;

    /// <summary>
    /// Gets the agent with the name, adding it when it isn't there yet.
    /// </summary>
    /// <param name="name">The technical name of the agent.</param>
    /// <returns>The agent's definition.</returns>
    public AIAgentDefinition GetOrAdd(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (!_agents.TryGetValue(name, out var definition))
        {
            definition = new AIAgentDefinition(name);
            _agents[name] = definition;
        }

        return definition;
    }
}
