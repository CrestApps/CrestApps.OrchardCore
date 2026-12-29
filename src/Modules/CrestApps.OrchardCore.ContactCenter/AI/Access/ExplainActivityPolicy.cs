using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.ContactCenter.Core;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ContactCenter.AI.Access;

/// <summary>
/// Checks that the caller may monitor the contact center and oversees a queue or campaign the activity is in, as the live
/// dashboard decides it. An activity outside a campaign, such as an inbound call, is in the queue of its queue item,
/// reservations and call; one in no queue at all is placed by the queues its agent is signed in to.
/// </summary>
internal sealed class ExplainActivityPolicy : AIToolRecordPolicy<ActivityWork>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ExplainActivityPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public ExplainActivityPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => ContactCenterPermissions.MonitorContactCenter;

    /// <inheritdoc/>
    protected override async ValueTask<ActivityWork> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        var activityId = ContactCenterAIToolBase.Read(context.Arguments, "activityId");
        var services = context.Services;
        var activity = activityId is null
            ? null
            : await services.GetRequiredService<IOmnichannelActivityManager>().FindByIdAsync(activityId, cancellationToken);

        if (activity is null)
        {
            return null;
        }

        var reservations = await services.GetRequiredService<IActivityReservationManager>().GetActiveByActivityAsync(activity.ItemId, cancellationToken) ?? [];

        return new ActivityWork(
            activity,
            await services.GetRequiredService<IQueueItemManager>().FindByActivityIdAsync(activity.ItemId, cancellationToken),
            [.. reservations.Where(reservation => !reservation.IsResolved)],
            await services.GetRequiredService<IInteractionManager>().FindByActivityIdAsync(activity.ItemId, cancellationToken));
    }

    /// <inheritdoc/>
    protected override async Task<bool> IsAuthorizedAsync(AIToolAccessContext context, ActivityWork record)
    {
        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return false;
        }

        var campaignId = record.Activity.CampaignId;
        string[] queueIds =
        [
            string.IsNullOrEmpty(campaignId) ? null : ContactCenterConstants.CampaignQueue.CreateId(campaignId),
            record.QueueItem?.QueueId,
            record.Interaction?.QueueId,
            .. record.Reservations.Select(reservation => reservation.QueueId),
        ];

        // Only an activity in no queue at all is placed by its agents, so the agents are read for that one alone.
        var agents = queueIds.All(string.IsNullOrWhiteSpace)
            ? await FindAgentsAsync(context.Services, record)
            : [];

        var oversightQueueIds = ContactCenterLookups.GetOversightQueueIds(queueIds, agents);

        return (await ContactCenterLookups.OverseenAsync(context.Services, context.User, oversightQueueIds, CancellationToken.None)).Count > 0;
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        var activityId = ContactCenterAIToolBase.Read(context.Arguments, "activityId");

        return activityId is null
            ? "Say which activity to explain: its activity id."
            : $"The current user oversees no queue or campaign with an activity that has the id '{activityId}'. Check the id. If it is right, an administrator can add the queue or campaign to the user's agent entitlements.";
    }

    private static async Task<IReadOnlyList<AgentProfile>> FindAgentsAsync(IServiceProvider services, ActivityWork record)
    {
        string[] agentIds =
        [
            record.QueueItem?.AgentId,
            record.Interaction?.AgentId,
            .. record.Reservations.Select(reservation => reservation.AgentId),
        ];
        var assignedUserId = record.Activity.AssignedToId;

        return [.. (await services.GetRequiredService<IAgentProfileManager>().GetAllAsync(CancellationToken.None) ?? [])
            .Where(agent => agent is not null &&
                ((!string.IsNullOrEmpty(agent.ItemId) && agentIds.Contains(agent.ItemId, StringComparer.Ordinal)) ||
                (!string.IsNullOrEmpty(assignedUserId) && string.Equals(agent.UserId, assignedUserId, StringComparison.Ordinal))))];
    }
}
