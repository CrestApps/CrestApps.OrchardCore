using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.ContactCenter.Core;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ContactCenter.AI.Access;

/// <summary>
/// Checks that the caller may monitor the contact center and may be told about the agent the call names: one who works in a
/// queue or campaign the caller oversees, or in none. The agent is looked for among those alone, so a name never tells who
/// works in somebody else's queues, and the agent found is handed to the tool.
/// </summary>
internal sealed class ExplainAgentPolicy : AIToolPermissionPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ExplainAgentPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public ExplainAgentPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => ContactCenterPermissions.MonitorContactCenter;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Refuse();
        }

        var agentText = ContactCenterAIToolBase.Read(context.Arguments, "agent");

        if (agentText is null)
        {
            return AIToolAccessDecision.Refuse("Say which agent to explain: their user name, display name or agent id.");
        }

        var (agent, candidates) = ContactCenterLookups.FindAgent(
            await ContactCenterLookups.GetVisibleAgentsAsync(context.Services, context.User, cancellationToken),
            agentText);

        if (agent is not null)
        {
            return AIToolAccessDecision.Allow(agent);
        }

        return AIToolAccessDecision.Refuse(candidates.Count == 0
            ? $"The current user oversees no agent that matches '{agentText}'. Use {AgentRosterTool.ToolName} to list the agents they oversee."
            : ContactCenterLookups.DescribeCandidates(agentText, candidates));
    }
}
