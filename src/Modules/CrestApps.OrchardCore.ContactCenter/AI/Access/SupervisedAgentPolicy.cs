using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.ContactCenter.Core;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ContactCenter.AI.Access;

/// <summary>
/// Checks what the live dashboard checks before a supervisor acts on an agent: the permission of the action, and that the
/// supervisor oversees one of the agent's queues. An agent who changes their own state needs the permission to sign in to
/// queues, as in the agent workspace.
/// </summary>
internal sealed class SupervisedAgentPolicy : AIToolPermissionPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SupervisedAgentPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public SupervisedAgentPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => ContactCenterPermissions.MonitorContactCenter;

    /// <summary>
    /// Determines whether a user may pick the tool: a supervisor, or an agent, who may change their own state.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return await AuthorizationService.AuthorizeAsync(user, Permission) ||
            await AuthorizationService.AuthorizeAsync(user, ContactCenterPermissions.SignIntoQueues);
    }

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var agentText = new ContactCenterToolArguments(context.Arguments).GetString("agentId");

        if (agentText is null)
        {
            if (context.ToolName != SetContactCenterAgentStateTool.TheName)
            {
                return AIToolAccessDecision.Refuse("The agentId argument is required.");
            }

            return await AuthorizationService.AuthorizeAsync(context.User, ContactCenterPermissions.SignIntoQueues)
                ? AIToolAccessDecision.Allow()
                : AIToolAccessDecision.Refuse("The current user may not sign in to contact center queues, so they have no agent state to change.");
        }

        // A message only needs to watch the contact center; the other actions change an agent's work.
        var permission = context.ToolName == SendMessageToContactCenterAgentTool.TheName
            ? Permission
            : ContactCenterPermissions.InterveneInCalls;

        if (!await AuthorizationService.AuthorizeAsync(context.User, permission))
        {
            return AIToolAccessDecision.Refuse();
        }

        var agent = await LiveCallTargets.FindAgentAsync(context.Services, agentText, cancellationToken);

        return agent is not null && await SupervisesAsync(context, agent, cancellationToken)
            ? AIToolAccessDecision.Allow(agent)
            : AIToolAccessDecision.Refuse($"The current user supervises no agent with the ID or user name '{agentText}'.");
    }

    private static async Task<bool> SupervisesAsync(AIToolAccessContext context, AgentProfile agent, CancellationToken cancellationToken)
    {
        // The queues feature registers the service; agents can be used without it, and then nobody supervises anybody.
        var queueAuthorizationService = context.Services.GetService<ISupervisorQueueAuthorizationService>();
        var userId = ContactCenterOperationsSupport.GetUserId(context.User);

        if (queueAuthorizationService is null || userId is null)
        {
            return false;
        }

        foreach (var queueId in agent.QueueIds.Concat(agent.AllowedQueueIds).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (await queueAuthorizationService.IsAuthorizedAsync(context.User, userId, queueId, cancellationToken))
            {
                return true;
            }
        }

        return false;
    }
}
