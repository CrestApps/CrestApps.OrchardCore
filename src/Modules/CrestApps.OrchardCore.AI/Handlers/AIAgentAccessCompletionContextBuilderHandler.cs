using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.AI.Handlers;

/// <summary>
/// Lets a chat use only the agents the person chatting may use. Being allowed to chat with an assistant isn't enough: of
/// the agents ticked on the assistant or the chat interaction, only those the person's roles have the permission for
/// (<c>Access AI agent - {name}</c>, or <c>Access any AI agent</c>) are offered. A visitor who isn't signed in gets the
/// Anonymous role's agents.
/// </summary>
/// <remarks>
/// It runs after the context is built, so it sees the agents from the profile, the chat interaction and the caller's
/// own changes. A run without a web request, such as a workflow or a background task, has no person to check, so it
/// keeps the agents its profile names. An agent set to Always available is not ticked, so this does not limit it.
/// </remarks>
internal sealed class AIAgentAccessCompletionContextBuilderHandler : IAICompletionContextBuilderHandler
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentAccessCompletionContextBuilderHandler"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="logger">The logger.</param>
    public AIAgentAccessCompletionContextBuilderHandler(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        ILogger<AIAgentAccessCompletionContextBuilderHandler> logger)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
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

        var httpContext = _httpContextAccessor.HttpContext;

        if (httpContext is null)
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
                isAllowed = await _authorizationService.AuthorizeAsync(httpContext.User, AIPermissions.AccessAIAgent, (object)agentName);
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
