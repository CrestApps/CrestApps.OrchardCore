using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core.Models;

namespace CrestApps.OrchardCore.AI.Core;

/// <summary>
/// Holds the AI agent the current code is running, so every request it sends to an AI provider (the model's answers,
/// searches, images, and those of the tools it calls) is counted as that agent's.
/// </summary>
/// <remarks>
/// The usage of a chat session already names the session's profile. Begin a scope where a profile runs without one, such
/// as a workflow or a ticket, beside the <see cref="AIUsageScope"/> that names the feature. An agent another profile calls
/// gets its scope from the tool registry. It flows with the async call, and scopes nest: disposing one restores the agent
/// that was current before it.
/// </remarks>
public static class AIAgentUsageScope
{
    private static readonly AsyncLocal<AIAgentUsage> _current = new();

    /// <summary>
    /// Gets the agent the current code is running, or <see langword="null"/> outside one.
    /// </summary>
    public static AIAgentUsage Current => _current.Value;

    /// <summary>
    /// Counts the requests made until the returned scope is disposed as the profile's.
    /// </summary>
    /// <param name="profile">The AI profile that runs.</param>
    /// <returns>The scope, which restores the previous agent when disposed.</returns>
    public static IDisposable Begin(AIProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        return Begin(new AIAgentUsage
        {
            ProfileId = profile.ItemId,
            Name = string.IsNullOrWhiteSpace(profile.DisplayText) ? profile.Name : profile.DisplayText,
        });
    }

    /// <summary>
    /// Counts the requests made until the returned scope is disposed as the agent's.
    /// </summary>
    /// <param name="agent">The agent that runs.</param>
    /// <returns>The scope, which restores the previous agent when disposed.</returns>
    public static IDisposable Begin(AIAgentUsage agent)
    {
        ArgumentNullException.ThrowIfNull(agent);

        var scope = new Scope(_current.Value);
        _current.Value = agent;

        return scope;
    }

    private sealed class Scope : IDisposable
    {
        private readonly AIAgentUsage _previous;

        public Scope(AIAgentUsage previous)
        {
            _previous = previous;
        }

        public void Dispose()
        {
            _current.Value = _previous;
        }
    }
}
