using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.Services;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.AI.Handlers;

/// <summary>
/// Lets a chat use only the agents its caller may use. Being allowed to chat with an assistant isn't enough: of the
/// agents ticked on the assistant or the chat interaction, only those whose own "Who may use it" rule lets the caller in
/// stay, as the access gate decides when it offers an agent: a person, a visitor, or the service identity of work nobody
/// watches. An agent that no longer exists is left out.
/// </summary>
/// <remarks>
/// It runs after the context is built, so it sees the agents from the profile, the chat interaction and the caller's
/// own changes. An agent set to Always available is not ticked, so this does not limit it.
/// </remarks>
internal sealed class AIAgentAccessCompletionContextBuilderHandler : IAICompletionContextBuilderHandler
{
    private readonly IServiceProvider _serviceProvider;
    private readonly IAIProfileManager _profileManager;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentAccessCompletionContextBuilderHandler"/> class.
    /// </summary>
    /// <param name="serviceProvider">The services, for the access gate and the caller of the run.</param>
    /// <param name="profileManager">The profiles, for each agent's rule.</param>
    /// <param name="logger">The logger.</param>
    public AIAgentAccessCompletionContextBuilderHandler(
        IServiceProvider serviceProvider,
        IAIProfileManager profileManager,
        ILogger<AIAgentAccessCompletionContextBuilderHandler> logger)
    {
        _serviceProvider = serviceProvider;
        _profileManager = profileManager;
        _logger = logger;
    }

    /// <inheritdoc/>
    public Task BuildingAsync(AICompletionContextBuildingContext context)
    {
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public async Task BuiltAsync(AICompletionContextBuiltContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var agentNames = context.Context?.AgentNames;

        if (agentNames is not { Length: > 0 })
        {
            return;
        }

        var allowed = new List<string>(agentNames.Length);

        foreach (var agentName in agentNames)
        {
            if (string.IsNullOrWhiteSpace(agentName))
            {
                continue;
            }

            bool isAllowed;

            try
            {
                var agent = await _profileManager.FindProfileOrAgentByNameAsync(agentName);

                isAllowed = agent is { Type: AIProfileType.Agent } &&
                    await _serviceProvider.IsAIToolOfferedAsync(AIToolAccessSubject.ForAgentProfile(agent));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // A check that fails never lets the agent through.
                _logger.LogWarning(ex, "Checking the permission to use the AI agent '{AgentName}' failed, so the agent is left out.", agentName);
                isAllowed = false;
            }

            if (isAllowed)
            {
                allowed.Add(agentName);
            }
        }

        if (allowed.Count != agentNames.Length)
        {
            context.Context.AgentNames = [.. allowed];
        }
    }
}
