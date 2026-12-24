using System.Security.Claims;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.AI.A2A.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Conversations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.A2A.Services;

/// <summary>
/// Gets and runs the agents an A2A caller may use: the agents the A2A host settings expose, that the caller may chat with
/// (<see cref="AIPermissions.QueryAnyAIProfile"/>, or the profile's own query permission) and that their own
/// <c>Who may use it</c> rule offers to the caller, as the MCP server decides. The agent card, the well-known card and
/// every run use it; each run is decided again by the access gate right before the agent runs and audited, as an MCP
/// client's call of an agent is.
/// </summary>
internal static class A2AExposedAgents
{
    /// <summary>
    /// The answer to a request for an agent the caller may not use, or that does not exist: the same for both, so a
    /// caller can't learn which agents exist.
    /// </summary>
    public const string NotFoundMessage = "The requested agent was not found.";

    /// <summary>
    /// The answer to a request that names no agent when the caller may use none.
    /// </summary>
    public const string NoAgentsMessage = "No agents are available to process this request.";

    /// <summary>
    /// Gets the exposed agents the caller may use.
    /// </summary>
    /// <param name="services">The services of the request.</param>
    /// <param name="user">The caller; a caller who is not signed in gets the Anonymous role's permissions.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The agents, in the order the profile manager lists them.</returns>
    public static async Task<IReadOnlyList<AIProfile>> GetAsync(IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);

        // The gate reads the caller from the user accessor; the well-known card reads its caller with the A2A host's own
        // schemes, which the request's user may not hold.
        using var userScope = BeginCallerScope(services, user);

        return await GetCoreAsync(services, user, null, cancellationToken);
    }

    /// <summary>
    /// Finds the agent a request runs: the one it names, or the first agent the caller may use when it names none. A
    /// named agent that is not exposed, that the caller may not use or that does not exist is not found, never answered
    /// by another agent. A request for an exposed agent the caller may not use is audited, as a refused MCP call is.
    /// </summary>
    /// <param name="services">The services of the request.</param>
    /// <param name="user">The caller.</param>
    /// <param name="requestedName">The agent the request names, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The agent, or <see langword="null"/> and why there is none.</returns>
    public static async Task<(AIProfile Profile, string Error)> ResolveAsync(
        IServiceProvider services,
        ClaimsPrincipal user,
        string requestedName,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);

        using var userScope = BeginCallerScope(services, user);
        using var callPath = AIToolCallPath.Begin(AIToolCallPath.A2A);

        var denied = new List<AIProfile>();
        var profiles = await GetCoreAsync(services, user, denied, cancellationToken);
        var (profile, error) = SelectAgent(profiles, requestedName);

        if (profile is null && !string.IsNullOrEmpty(requestedName))
        {
            var refused = denied.FirstOrDefault(agent => string.Equals(agent.Name, requestedName, StringComparison.OrdinalIgnoreCase));

            if (refused is not null)
            {
                await AIToolAuditor.RecordCallAsync(
                    services,
                    AIToolAccessSubject.ForAgentProfile(refused),
                    AIToolCaller.From(services.GetService<IUserAccessor>()),
                    AIToolAuditOutcome.Denied,
                    "not_offered",
                    new AIFunctionArguments { Services = services },
                    services.GetService<ILogger<OrchardCoreA2AAgentRun>>(),
                    cancellationToken);
            }
        }

        return (profile, error);
    }

    /// <summary>
    /// Runs an agent for the caller, as an MCP client's call of an agent runs: the access gate decides the call right
    /// before the agent runs, and the call, or its refusal, is handed to the <see cref="IAIToolAuditSink"/> under the
    /// <see cref="AIToolCallPath.A2A"/> path.
    /// </summary>
    /// <param name="services">The services of the request.</param>
    /// <param name="user">The caller.</param>
    /// <param name="agent">The agent.</param>
    /// <param name="run">Runs the agent and returns its answer.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the agent ran, and its answer; <see cref="NotFoundMessage"/> when the call was refused.</returns>
    public static async Task<(bool Ran, string Text)> RunAsync(
        IServiceProvider services,
        ClaimsPrincipal user,
        AIProfile agent,
        Func<CancellationToken, Task<string>> run,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(agent);
        ArgumentNullException.ThrowIfNull(run);

        using var userScope = BeginCallerScope(services, user);
        using var callPath = AIToolCallPath.Begin(AIToolCallPath.A2A);

        var agentRun = new OrchardCoreA2AAgentRun(agent, run);
        var function = agentRun.WithAccessCheck(AIToolAccessSubject.ForAgentProfile(agent), services.GetService<ILogger<OrchardCoreA2AAgentRun>>());
        var result = await function.InvokeAsync(new AIFunctionArguments { Services = services }, cancellationToken);

        // A refused call is answered as an agent that is not found, so a caller can't learn which agents exist.
        return agentRun.Ran
            ? (true, result?.ToString())
            : (false, NotFoundMessage);
    }

    /// <summary>
    /// Picks the agent a request runs: the one it names, or the first agent when it names none. A named agent that is not
    /// among the agents is not found; the request never runs another agent instead.
    /// </summary>
    /// <param name="profiles">The agents the caller may use.</param>
    /// <param name="requestedName">The agent the request names, or <see langword="null"/>.</param>
    /// <returns>The agent, or <see langword="null"/> and why there is none.</returns>
    internal static (AIProfile Profile, string Error) SelectAgent(IReadOnlyList<AIProfile> profiles, string requestedName)
    {
        if (!string.IsNullOrEmpty(requestedName))
        {
            var named = profiles?.FirstOrDefault(profile => string.Equals(profile.Name, requestedName, StringComparison.OrdinalIgnoreCase));

            return named is null
                ? (null, NotFoundMessage)
                : (named, null);
        }

        return profiles is { Count: > 0 }
            ? (profiles[0], null)
            : (null, NoAgentsMessage);
    }

    /// <summary>
    /// Determines whether the A2A host settings expose an agent. Exposing all agents leaves out the ones built into the
    /// application: they work on the documents of a chat, which an A2A client has none of, and are open to anyone.
    /// </summary>
    /// <param name="settings">The A2A host settings.</param>
    /// <param name="profile">The agent profile.</param>
    /// <returns><see langword="true"/> when the agent is exposed.</returns>
    public static bool IsExposed(A2AHostSettings settings, AIProfile profile)
        => settings is not null &&
            !string.IsNullOrEmpty(profile?.Name) &&
            !AIProfileVersionCopy.IsCopy(profile) &&
            (settings.ExposeAllAgents ? !profile.IsSystemAgent() : settings.Agents?.Contains(profile.Name, StringComparer.OrdinalIgnoreCase) == true);

    // Expects the caller's scope to be open, so the gate reads the same caller the permission check does.
    private static async Task<IReadOnlyList<AIProfile>> GetCoreAsync(IServiceProvider services, ClaimsPrincipal user, List<AIProfile> denied, CancellationToken cancellationToken)
    {
        var settings = await services.GetRequiredService<ISiteService>().GetSettingsAsync<A2AHostSettings>();
        var profiles = await services.GetRequiredService<IAIProfileManager>().GetAsync(AIProfileType.Agent, cancellationToken);
        var authorizationService = services.GetRequiredService<IAuthorizationService>();
        var caller = user ?? new ClaimsPrincipal(new ClaimsIdentity());
        var agents = new List<AIProfile>();

        foreach (var profile in profiles ?? [])
        {
            if (!IsExposed(settings, profile))
            {
                continue;
            }

            // The agent's own rule decides too, as it does on the MCP server: an agent for signed-in users is never
            // offered to a visitor, an API key or an application, whatever the Anonymous role may query.
            if (await authorizationService.AuthorizeAsync(caller, AIPermissions.QueryAnyAIProfile, profile) &&
                await services.IsAIAgentOfferedAsync(profile, cancellationToken))
            {
                agents.Add(profile);
            }
            else
            {
                denied?.Add(profile);
            }
        }

        return agents;
    }

    // The A2A request's caller is the user the A2A host's schemes authenticated; the gate and the audit read the caller
    // from the user accessor, so it is named for the work. Without an accessor the gate takes the caller for a visitor.
    private static IDisposable BeginCallerScope(IServiceProvider services, ClaimsPrincipal user)
        => services.GetService<IUserAccessor>()?.BeginScope(user ?? new ClaimsPrincipal(new ClaimsIdentity()));
}
