using System.Security.Claims;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core.Conversations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// Decides whether a user may pick an agent in an editor: the profile and template agent checkboxes, the chat interaction
/// agents, the A2A host's exposed agents and every other way to change a profile's agents. The agent's own "Who may use
/// it" rule decides, through the access gate, as it does when the agent is offered to a caller; holders of
/// <c>Access any AI agent</c> may pick every agent. Holding the agent's own permission counts only while its rule is the
/// default.
/// </summary>
public static class AIAgentPicking
{
    /// <summary>
    /// Determines whether a user may pick an agent.
    /// </summary>
    /// <param name="services">The services, for the authorization service and the access gate, or <see langword="null"/> for none, which lets nobody pick an agent.</param>
    /// <param name="user">The user, or <see langword="null"/> for nobody, who may pick none.</param>
    /// <param name="agent">The agent profile.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when the user may pick the agent.</returns>
    public static async Task<bool> MayPickAsync(IServiceProvider services, ClaimsPrincipal user, AIProfile agent, CancellationToken cancellationToken = default)
    {
        // A copy of an earlier version runs only where it is chosen by its ID, never as an agent a profile or chat picks.
        if (services is null || user is null || agent is null || string.IsNullOrEmpty(agent.Name) || AIProfileVersionCopy.IsCopy(agent))
        {
            return false;
        }

        if (await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, AIPermissions.AccessAnyAIAgent))
        {
            return true;
        }

        var gate = services.GetService<IAIToolAccessGate>();

        return gate is not null &&
            await gate.CanOfferAsync(AIToolAccessSubject.ForAgentProfile(agent), AIToolCallerPrincipal.GetCaller(user), cancellationToken);
    }
}
