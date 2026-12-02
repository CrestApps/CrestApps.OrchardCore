using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.AI.Agents;

/// <summary>
/// Registers the specialist AI agents a feature adds.
/// </summary>
public static class AIAgentServiceCollectionExtensions
{
    /// <summary>
    /// Adds a specialist AI agent. Call it from the startup of the feature that owns the agent's area, in a startup that
    /// requires the AI feature (<see cref="AIFeatureIds.Area"/>), so the agent exists only while that feature is on. Its
    /// tools may come from other modules: name them as strings, and the agent carries only the ones that are on.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="name">The technical name of the agent, such as <c>content-agent</c>. It never changes.</param>
    /// <param name="configure">Sets the agent's display text, description, instructions and tools.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddAIAgent(this IServiceCollection services, string name, Action<AIAgentDefinition> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(configure);

        services.Configure<AIAgentOptions>(options => configure(options.GetOrAdd(name)));

        return services;
    }
}
