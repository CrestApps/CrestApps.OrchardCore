using System.Security.Claims;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Core;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.ContactCenter.Services;
using CrestApps.OrchardCore.ContactCenter.ViewModels;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Users;
using OrchardCore.Users.Indexes;
using OrchardCore.Users.Models;
using YesSql;
using YesSql.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.ContactCenter.Endpoints;

internal static partial class SupervisorDashboardEndpoints
{
    private const int AgentPageSize = 200;
    private const int UserQueryBatchSize = 500;

    public const string StateRouteName = "ContactCenterSupervisorDashboardState";
    public const string EngageRouteName = "ContactCenterSupervisorDashboardEngage";
    public const string DispatchRouteName = "ContactCenterSupervisorDashboardDispatch";
    public const string DialerRouteName = "ContactCenterSupervisorDashboardDialer";

    public static IEndpointRouteBuilder AddSupervisorDashboardEndpoints(this IEndpointRouteBuilder builder)
    {
        builder.MapGet("Admin/contact-center/dashboard/state", HandleStateAsync)
            .WithName(StateRouteName);

        builder.MapPost("Admin/contact-center/dashboard/engage", HandleEngageAsync)
            .WithName(EngageRouteName);

        builder.MapGet("Admin/contact-center/dashboard/dispatch", HandleDispatchAsync)
            .WithName(DispatchRouteName);

        builder.MapGet("Admin/contact-center/dashboard/dialer", HandleDialerAsync)
            .WithName(DialerRouteName);

        return builder;
    }

    [NotUserActivity]
    internal static async Task<IResult> HandleStateAsync(
        IAuthorizationService authorizationService,
        IActivityQueueManager queueManager,
        IQueueItemManager queueItemManager,
        IAgentProfileManager agentManager,
        IInteractionManager interactionManager,
        ISupervisorQueueAuthorizationService supervisorQueueAuthorizationService,
        IEnumerable<IContactCenterMonitoringService> monitoringServices,
        ISession session,
        IDisplayNameProvider displayNameProvider,
        IClock clock,
        SupervisorDashboardInterventionDescriber interventions,
        IStaleAgentWorkService staleWorkService,
        HttpContext httpContext)
    {
        if (!await authorizationService.AuthorizeAsync(httpContext.User, ContactCenterPermissions.MonitorContactCenter))
        {
            return TypedResults.Forbid();
        }

        var now = clock.UtcNow;
        var model = new SupervisorDashboardStateViewModel
        {
            ServerTimeUtc = now,
            CanIntervene = await authorizationService.AuthorizeAsync(httpContext.User, ContactCenterPermissions.InterveneInCalls),
            CanMessage = true,
        };

        var agents = await ListAgentsAsync(agentManager, httpContext.RequestAborted);
        var queues = await queueManager.GetEnabledAsync(httpContext.RequestAborted);
        var monitoringService = monitoringServices.FirstOrDefault();
        var supervisorId = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var authorizedQueueIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var queueAuthorizationCache = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrEmpty(supervisorId))
        {
            return TypedResults.Forbid();
        }

        foreach (var queue in queues)
        {
            if (!await IsQueueAuthorizedAsync(
                supervisorQueueAuthorizationService,
                queueAuthorizationCache,
                httpContext.User,
                supervisorId,
                queue.ItemId,
                httpContext.RequestAborted))
            {
                continue;
            }

            authorizedQueueIds.Add(queue.ItemId);
        }

        // Waiting depth is read for every authorized queue on every poll, so it is loaded in a single batched
        // query rather than one query per queue.
        var waitingCounts = authorizedQueueIds.Count == 0
            ? new Dictionary<string, int>(StringComparer.Ordinal)
            : await queueItemManager.CountWaitingByQueueIdsAsync(authorizedQueueIds, httpContext.RequestAborted);

        foreach (var queue in queues)
        {
            if (!authorizedQueueIds.Contains(queue.ItemId))
            {
                continue;
            }

            var waitingCount = waitingCounts.TryGetValue(queue.ItemId, out var count) ? count : 0;
            var longestWaiting = await queueItemManager.FindLongestWaitingAsync(queue.ItemId, httpContext.RequestAborted);
            var signedInAgents = agents
                .Where(agent => agent.QueueIds.Contains(queue.ItemId, StringComparer.OrdinalIgnoreCase))
                .ToArray();
            var longestWaitSeconds = longestWaiting is null
                ? 0
                : (int)Math.Max(0, (now - longestWaiting.EnqueuedUtc).TotalSeconds);
            var slaBreachCount = queue.SlaThresholdSeconds > 0
                ? await queueItemManager.CountWaitingOlderThanAsync(
                    queue.ItemId,
                    now.AddSeconds(-queue.SlaThresholdSeconds),
                    httpContext.RequestAborted)
                : 0;

            model.Queues.Add(new SupervisorQueueViewModel
            {
                Id = queue.ItemId,
                Name = queue.Name,
                WaitingCount = waitingCount,
                SignedInAgentCount = signedInAgents.Length,
                AvailableAgentCount = signedInAgents.Count(agent => agent.PresenceStatus == AgentPresenceStatus.Available),
                BusyAgentCount = signedInAgents.Count(agent => agent.PresenceStatus is AgentPresenceStatus.Reserved or AgentPresenceStatus.Busy or AgentPresenceStatus.WrapUp),
                NotReadyAgentCount = signedInAgents.Count(agent => agent.PresenceStatus is not AgentPresenceStatus.Available and not AgentPresenceStatus.Reserved and not AgentPresenceStatus.Busy and not AgentPresenceStatus.WrapUp),
                LongestWaitSeconds = longestWaitSeconds,
                SlaBreachCount = slaBreachCount,
                SlaThresholdSeconds = queue.SlaThresholdSeconds,
            });

            model.TotalWaiting += waitingCount;
        }

        // A campaign's work runs under a queue of its own that is never stored, so no queue tile shows it; an agent signed
        // in only to campaigns is still on the board of a supervisor who oversees one of them.
        foreach (var campaignQueueId in agents.SelectMany(CampaignQueueIds).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (await IsQueueAuthorizedAsync(
                supervisorQueueAuthorizationService,
                queueAuthorizationCache,
                httpContext.User,
                supervisorId,
                campaignQueueId,
                httpContext.RequestAborted))
            {
                authorizedQueueIds.Add(campaignQueueId);
            }
        }

        var scopedAgents = agents
            .Where(agent => agent.QueueIds.Any(authorizedQueueIds.Contains) || CampaignQueueIds(agent).Any(authorizedQueueIds.Contains))
            .ToArray();
        var scopedAgentIds = scopedAgents
            .Select(agent => agent.ItemId)
            .ToArray();

        // The agent grid previously issued three queries per agent (active interaction, active count, and a
        // user lookup for the display name). Each is now resolved once for the whole scoped set so a poll's
        // cost no longer scales with the number of agents on watch.
        var activeInteractionsByAgent = await ResolveActiveInteractionsAsync(
            interactionManager,
            scopedAgentIds,
            httpContext.RequestAborted);
        var activeInteractionCounts = scopedAgentIds.Length == 0
            ? new Dictionary<string, int>(StringComparer.Ordinal)
            : await interactionManager.CountActiveByAgentIdsAsync(scopedAgentIds, httpContext.RequestAborted);
        var agentDisplayNames = await ResolveAgentDisplayNamesAsync(
            scopedAgents,
            session,
            displayNameProvider,
            httpContext.RequestAborted);
        var phoneCalls = await interventions.FindPhoneCallsAsync(
            scopedAgents.Where(agent => !activeInteractionsByAgent.ContainsKey(agent.ItemId)).Select(agent => agent.UserId),
            httpContext.RequestAborted);

        // Work an agent is wrongly holding -- a call that is over but still on their line -- is looked for once for the
        // whole scoped set; the provider's answers about calls are reused for a short time between polls.
        var staleWork = await staleWorkService.DetectAsync(scopedAgents, httpContext.RequestAborted);

        // The activity each working agent holds is linked for a supervisor who may complete it for them: dialer work must
        // be completed before the agent is available again, so completing a stuck one is how the agent is let go.
        model.CanCompleteActivities = await authorizationService.AuthorizeAsync(httpContext.User, OmnichannelConstants.Permissions.CompleteActivity);

        var heldActivities = model.CanCompleteActivities
            ? await ResolveHeldActivitiesAsync(queueItemManager, scopedAgents, activeInteractionsByAgent, httpContext.RequestAborted)
            : new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var agent in scopedAgents)
        {
            activeInteractionsByAgent.TryGetValue(agent.ItemId, out var activeInteraction);
            var canMonitorActiveInteraction = activeInteraction is not null &&
                await IsQueueAuthorizedAsync(
                    supervisorQueueAuthorizationService,
                    queueAuthorizationCache,
                    httpContext.User,
                    supervisorId,
                    activeInteraction.QueueId,
                    httpContext.RequestAborted);
            var activeInteractions = canMonitorActiveInteraction
                && activeInteractionCounts.TryGetValue(agent.ItemId, out var activeCount)
                ? activeCount
                : 0;
            var availableMonitoringModes = activeInteraction is null || monitoringService is null || !canMonitorActiveInteraction
                ? []
                : await monitoringService.GetAvailableModesAsync(activeInteraction, httpContext.RequestAborted);

            var row = new SupervisorAgentViewModel
            {
                AgentId = agent.ItemId,
                UserId = agent.UserId,
                DisplayName = agentDisplayNames.TryGetValue(agent.ItemId, out var displayName) ? displayName : "Unknown agent",
                PresenceStatus = agent.PresenceStatus.ToString(),
                PresenceReason = agent.PresenceReason,
                IdleSinceUtc = agent.PresenceStatus == AgentPresenceStatus.Available
                    ? agent.IdleSinceUtc ?? agent.PresenceChangedUtc
                    : null,
                QueueCount = agent.QueueIds.Count,
                QueueIds = agent.QueueIds
                    .Where(queueId => authorizedQueueIds.Contains(queueId) && ContactCenterConstants.CampaignQueue.GetCampaignId(queueId) is null)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray(),
                CampaignIds = (agent.CampaignIds ?? []).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
                ActiveInteractions = activeInteractions,
                ActiveInteractionId = canMonitorActiveInteraction ? activeInteraction?.ItemId : null,
                AvailableMonitoringModes = availableMonitoringModes
                    .Select(mode => mode.ToString())
                    .ToArray(),
                CurrentActivityId = heldActivities.TryGetValue(agent.ItemId, out var heldActivityId) ? heldActivityId : null,
            };

            if (staleWork.TryGetValue(agent.ItemId, out var stale))
            {
                row.StaleWork = stale.Items
                    .Select(item => new SupervisorStaleWorkViewModel
                    {
                        Kind = item.Kind.ToString(),
                        Reason = item.Reason,
                        StartedUtc = item.StartedUtc,
                    })
                    .ToArray();
            }
            await interventions.DescribeAsync(
                row,
                canMonitorActiveInteraction ? activeInteraction : null,
                supervisorId,
                model.CanIntervene,
                activeInteraction is null && phoneCalls.TryGetValue(agent.UserId ?? string.Empty, out var phoneCall) ? phoneCall : null,
                httpContext.RequestAborted);

            model.Agents.Add(row);

            if (agent.PresenceStatus == AgentPresenceStatus.Available)
            {
                model.AvailableAgents++;
            }
        }

        model.Campaigns = await ResolveCampaignsAsync(model.Agents, httpContext.RequestServices, httpContext.RequestAborted);

        return TypedResults.Ok(model);
    }

    // The activity each agent is working on: their live call's, or else, for an agent who is reserved, busy or wrapping
    // up with no live call, the newest work routing or the dialer reserved or assigned to them. The open work is read in
    // one query for all of those agents, and only for them.
    internal static async Task<Dictionary<string, string>> ResolveHeldActivitiesAsync(
        IQueueItemManager queueItemManager,
        IReadOnlyCollection<AgentProfile> agents,
        IReadOnlyDictionary<string, Interaction> activeInteractions,
        CancellationToken cancellationToken)
    {
        var held = new Dictionary<string, string>(StringComparer.Ordinal);
        var withoutCall = new List<string>();

        foreach (var agent in agents)
        {
            if (activeInteractions.TryGetValue(agent.ItemId, out var interaction) && !string.IsNullOrEmpty(interaction?.ActivityItemId))
            {
                held[agent.ItemId] = interaction.ActivityItemId;

                continue;
            }

            if (agent.PresenceStatus is AgentPresenceStatus.Reserved or AgentPresenceStatus.Busy or AgentPresenceStatus.WrapUp)
            {
                withoutCall.Add(agent.ItemId);
            }
        }

        if (withoutCall.Count == 0)
        {
            return held;
        }

        var openWork = await queueItemManager.GetOpenByAgentIdsAsync(withoutCall, cancellationToken) ?? [];

        foreach (var group in openWork
            .Where(item => !string.IsNullOrEmpty(item?.AgentId) && !string.IsNullOrEmpty(item.ActivityItemId))
            .GroupBy(item => item.AgentId, StringComparer.Ordinal))
        {
            held[group.Key] = group
                .OrderByDescending(item => item.ModifiedUtc ?? item.QueueEnteredUtc)
                .First()
                .ActivityItemId;
        }

        return held;
    }

    // The queues a campaign agent's outbound work runs under: one per campaign they are signed in to, whether sign-in
    // recorded it among their queues or only among their campaigns.
    private static IEnumerable<string> CampaignQueueIds(AgentProfile agent)
        => agent.QueueIds
            .Where(queueId => ContactCenterConstants.CampaignQueue.GetCampaignId(queueId) is not null)
            .Concat((agent.CampaignIds ?? []).Where(id => !string.IsNullOrEmpty(id)).Select(ContactCenterConstants.CampaignQueue.CreateId));

    // Every campaign, by name, for the board's campaign filter, plus any a board agent is signed in to that the catalog no
    // longer has (shown by its id). A campaign nobody is signed in to is still offered: filtering by it answers "who is on
    // it" with nobody, which is an answer too. Campaigns are an optional feature; without their catalog there are only
    // the signed-in ids.
    private static async Task<IList<SupervisorCampaignViewModel>> ResolveCampaignsAsync(
        IEnumerable<SupervisorAgentViewModel> agents,
        IServiceProvider services,
        CancellationToken cancellationToken)
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (services.GetService<ICatalogManager<OmnichannelCampaign>>() is { } campaignManager)
        {
            foreach (var campaign in await campaignManager.GetAllAsync(cancellationToken))
            {
                if (campaign is not null && !string.IsNullOrEmpty(campaign.ItemId))
                {
                    names[campaign.ItemId] = string.IsNullOrWhiteSpace(campaign.DisplayText) ? campaign.ItemId : campaign.DisplayText;
                }
            }
        }

        foreach (var campaignId in agents.SelectMany(agent => agent.CampaignIds))
        {
            names.TryAdd(campaignId, campaignId);
        }

        return names
            .Select(entry => new SupervisorCampaignViewModel { Id = entry.Key, Name = entry.Value })
            .OrderBy(campaign => campaign.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static async Task<bool> IsQueueAuthorizedAsync(
        ISupervisorQueueAuthorizationService supervisorQueueAuthorizationService,
        Dictionary<string, bool> cache,
        ClaimsPrincipal principal,
        string supervisorId,
        string queueId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(queueId))
        {
            return false;
        }

        if (cache.TryGetValue(queueId, out var authorized))
        {
            return authorized;
        }

        // Every authorization check resolves the same supervisor profile, so the result is memoized per queue
        // for the request. This keeps the per-agent monitoring gate from reissuing the supervisor lookup once
        // for each busy agent on every poll.
        authorized = await supervisorQueueAuthorizationService.IsAuthorizedAsync(
            principal,
            supervisorId,
            queueId,
            cancellationToken);
        cache[queueId] = authorized;

        return authorized;
    }

    private static async Task<IReadOnlyDictionary<string, Interaction>> ResolveActiveInteractionsAsync(
        IInteractionManager interactionManager,
        string[] agentIds,
        CancellationToken cancellationToken)
    {
        var activeInteractionsByAgent = new Dictionary<string, Interaction>(StringComparer.Ordinal);

        if (agentIds.Length == 0)
        {
            return activeInteractionsByAgent;
        }

        var interactions = await interactionManager.GetActiveByAgentIdsAsync(agentIds, cancellationToken);

        foreach (var interaction in interactions)
        {
            if (string.IsNullOrEmpty(interaction.AgentId))
            {
                continue;
            }

            if (!activeInteractionsByAgent.TryGetValue(interaction.AgentId, out var existing)
                || interaction.CreatedUtc > existing.CreatedUtc)
            {
                activeInteractionsByAgent[interaction.AgentId] = interaction;
            }
        }

        return activeInteractionsByAgent;
    }

    private static async Task<IReadOnlyDictionary<string, string>> ResolveAgentDisplayNamesAsync(
        AgentProfile[] agents,
        ISession session,
        IDisplayNameProvider displayNameProvider,
        CancellationToken cancellationToken)
    {
        var displayNames = new Dictionary<string, string>(StringComparer.Ordinal);

        if (agents.Length == 0)
        {
            return displayNames;
        }

        var userIds = agents
            .Where(agent => !string.IsNullOrEmpty(agent.UserId))
            .Select(agent => agent.UserId)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var usersById = new Dictionary<string, IUser>(StringComparer.Ordinal);

        // Resolve every agent's user in bounded batches rather than one lookup per agent; the display-name
        // provider then works from the already-materialized user without touching the database again.
        foreach (var userIdBatch in userIds.Chunk(UserQueryBatchSize))
        {
            var users = await session.Query<User, UserIndex>(index => index.UserId.IsIn(userIdBatch))
                .ListAsync(cancellationToken);

            foreach (var user in users)
            {
                usersById[user.UserId] = user;
            }
        }

        foreach (var agent in agents)
        {
            string displayName = null;

            if (!string.IsNullOrEmpty(agent.UserId) && usersById.TryGetValue(agent.UserId, out var user))
            {
                displayName = await displayNameProvider.GetAsync(user, cancellationToken);
            }

            displayNames[agent.ItemId] = string.IsNullOrWhiteSpace(displayName)
                ? (string.IsNullOrWhiteSpace(agent.DisplayName) ? "Unknown agent" : agent.DisplayName)
                : displayName;
        }

        return displayNames;
    }

    private static async Task<IReadOnlyCollection<AgentProfile>> ListAgentsAsync(
        IAgentProfileManager agentManager,
        CancellationToken cancellationToken)
    {
        var agents = new List<AgentProfile>();
        var page = 1;

        while (true)
        {
            var result = await agentManager.PageAsync(page, AgentPageSize, new QueryContext(), cancellationToken);
            agents.AddRange(result.Entries);

            if (result.Entries.Count < AgentPageSize)
            {
                return agents;
            }

            page++;
        }
    }

    private static async Task<IResult> HandleEngageAsync(
        [FromForm] EngageRequest request,
        IAuthorizationService authorizationService,
        IAntiforgery antiforgery,
        IEnumerable<IContactCenterMonitoringService> monitoringServices,
        IInteractionManager interactionManager,
        ISupervisorQueueAuthorizationService supervisorQueueAuthorizationService,
        IContactCenterPhoneCallSupervisionService phoneCalls,
        HttpContext httpContext)
    {
        if (!await authorizationService.AuthorizeAsync(httpContext.User, ContactCenterPermissions.MonitorContactCenter))
        {
            return TypedResults.Forbid();
        }

        if (!await ContactCenterEndpointAntiforgery.ValidateRequestAsync(antiforgery, httpContext))
        {
            return TypedResults.BadRequest();
        }

        if (string.IsNullOrEmpty(request.InteractionId))
        {
            return TypedResults.BadRequest();
        }

        var monitoringService = monitoringServices.FirstOrDefault();

        if (monitoringService is null)
        {
            return TypedResults.BadRequest();
        }

        var supervisorId = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(supervisorId))
        {
            return TypedResults.Forbid();
        }

        // An agent's own phone call: the supervisor may listen to it when they oversee a queue its agent works.
        if (PhoneCallKey.IsPhoneCall(request.InteractionId))
        {
            if (!await phoneCalls.IsAuthorizedAsync(httpContext.User, supervisorId, request.InteractionId, httpContext.RequestAborted))
            {
                return TypedResults.NotFound();
            }

            var phoneResult = await phoneCalls.EngageAsync(request.InteractionId, supervisorId, httpContext.User, request.Mode, httpContext.RequestAborted);

            return TypedResults.Ok(new
            {
                phoneResult.Succeeded,
                ErrorMessage = phoneResult.Reason,
            });
        }

        var interaction = await interactionManager.FindByIdAsync(request.InteractionId, httpContext.RequestAborted);

        if (interaction is null ||
            !await supervisorQueueAuthorizationService.IsAuthorizedAsync(
                httpContext.User,
                supervisorId,
                interaction.QueueId,
                httpContext.RequestAborted))
        {
            return TypedResults.NotFound();
        }

        var result = await monitoringService.EngageAsync(
            request.InteractionId,
            supervisorId,
            httpContext.User,
            request.Mode,
            httpContext.RequestAborted);

        return TypedResults.Ok(new
        {
            result.Succeeded,
            ErrorMessage = result.Reason,
        });
    }

    private sealed class EngageRequest
    {
        public string InteractionId { get; set; }

        public MonitorMode Mode { get; set; }
    }
}
