using CrestApps.Core.Support;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Models;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContactCenter.Core.Services;

/// <summary>
/// Computes routing availability from administrative presence, live sessions, queue opt-in, capacity, and whether the
/// agent has a phone open that a call can ring.
/// </summary>
/// <remarks>
/// An agent set to Available whose soft phone never registered (a dismissed microphone prompt, a browser tab whose
/// sign-in lapsed while its live connection stayed up) was still given calls. A dialer call was answered by the customer,
/// the agent leg had no address to ring, and the customer was hung up on; the agent saw no call at all. Routing now asks
/// the voice provider and passes such an agent over until their phone registers.
/// </remarks>
public sealed class AgentAvailabilityService : IAgentAvailabilityService
{
    // How long to stay quiet about the same agent after saying they have no phone open. Routing asks every time it
    // looks for an agent, which for a paced campaign is several times a second.
    private static readonly TimeSpan _noPhoneOpenWarningInterval = TimeSpan.FromMinutes(5);

    private readonly IAgentProfileManager _agentManager;
    private readonly IAgentSessionManager _sessionManager;
    private readonly IInteractionManager _interactionManager;
    private readonly IAgentPhoneStatusService _phoneStatusService;
    private readonly IDistributedCache _cache;
    private readonly string _tenantName;
    private readonly AgentAvailabilityOptions _options;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgentAvailabilityService"/> class.
    /// </summary>
    /// <param name="agentManager">The agent profile manager.</param>
    /// <param name="sessionManager">The live agent session manager.</param>
    /// <param name="interactionManager">The interaction manager.</param>
    /// <param name="options">The availability policy.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="phoneStatusService">Tells whether an agent has a phone open; when no provider can tell, every agent counts as reachable.</param>
    /// <param name="cache">Keeps the warning about an agent with no phone open from repeating on every routing pass, across nodes.</param>
    /// <param name="shellSettings">The tenant, whose name keys the warning so tenants sharing a cache stay apart.</param>
    /// <param name="logger">The logger.</param>
    public AgentAvailabilityService(
        IAgentProfileManager agentManager,
        IAgentSessionManager sessionManager,
        IInteractionManager interactionManager,
        IOptions<AgentAvailabilityOptions> options,
        IClock clock,
        IAgentPhoneStatusService phoneStatusService,
        IDistributedCache cache,
        ShellSettings shellSettings,
        ILogger<AgentAvailabilityService> logger)
    {
        _agentManager = agentManager;
        _sessionManager = sessionManager;
        _interactionManager = interactionManager;
        _options = options.Value;
        _clock = clock;
        _phoneStatusService = phoneStatusService;
        _cache = cache;
        _tenantName = shellSettings.Name;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<AgentAvailability> GetAsync(
        string agentId,
        string queueId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(agentId);
        ArgumentException.ThrowIfNullOrEmpty(queueId);

        var agent = await _agentManager.FindByIdAsync(agentId, cancellationToken);

        // The gate's rules live in AgentRoutingEligibility, which the agent availability report explains an agent with,
        // so what a supervisor reads there is what is decided here.
        if (agent is null ||
            AgentRoutingEligibility.GetProfileIneligibility(agent, queueId) != AgentRoutingIneligibility.None)
        {
            return null;
        }

        var session = await _sessionManager.FindByUserIdAsync(agent.UserId, cancellationToken);
        var liveAfter = _clock.UtcNow - _options.HeartbeatTimeout;

        if (AgentRoutingEligibility.GetSessionIneligibility(session, queueId, liveAfter) != AgentRoutingIneligibility.None)
        {
            return null;
        }

        var activeInteractionCount = await _interactionManager.CountActiveByAgentAsync(agentId, cancellationToken);

        if (AgentRoutingEligibility.IsAtCapacity(agent, activeInteractionCount) ||
            (activeInteractionCount > 0 && (await GetAgentsOnCallAsync([agentId], cancellationToken)).Count > 0) ||
            await HasNoOpenPhoneAsync(agent, cancellationToken))
        {
            return null;
        }

        return new AgentAvailability
        {
            Agent = agent,
            LastHeartbeatUtc = session.LastHeartbeatUtc.Value,
            ActiveInteractionCount = activeInteractionCount,
        };
    }

    /// <inheritdoc/>
    public async Task<AgentAvailability> GetForDirectAsync(
        string agentId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(agentId);

        var agent = await _agentManager.FindByIdAsync(agentId, cancellationToken);

        // A direct-to-agent (personal line) offer deliberately skips queue entitlement and queue sign-in: the
        // agent is named on the entry point, so the only questions are whether they are present and set to
        // Available, have a live session, and are within capacity.
        if (agent is null ||
            agent.PresenceStatus != AgentPresenceStatus.Available)
        {
            return null;
        }

        var session = await _sessionManager.FindByUserIdAsync(agent.UserId, cancellationToken);
        var liveAfter = _clock.UtcNow - _options.HeartbeatTimeout;

        if (!AgentRoutingEligibility.IsSessionLive(session, liveAfter))
        {
            return null;
        }

        var activeInteractionCount = await _interactionManager.CountActiveByAgentAsync(agentId, cancellationToken);

        if (AgentRoutingEligibility.IsAtCapacity(agent, activeInteractionCount) ||
            (activeInteractionCount > 0 && (await GetAgentsOnCallAsync([agentId], cancellationToken)).Count > 0) ||
            await HasNoOpenPhoneAsync(agent, cancellationToken))
        {
            return null;
        }

        return new AgentAvailability
        {
            Agent = agent,
            LastHeartbeatUtc = session.LastHeartbeatUtc.Value,
            ActiveInteractionCount = activeInteractionCount,
        };
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyCollection<AgentAvailability>> GetForQueueAsync(
        string queueId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(queueId);

        var agents = await _agentManager.GetAvailableForQueueAsync(queueId, cancellationToken);

        if (agents.Count == 0)
        {
            return [];
        }

        var agentsByUserId = agents
            .Where(agent => !string.IsNullOrWhiteSpace(agent.UserId))
            .ToDictionary(agent => agent.UserId, StringComparer.Ordinal);
        var sessions = await _sessionManager.GetByUserIdsAsync(agentsByUserId.Keys.ToArray(), cancellationToken);
        var activeCounts = await _interactionManager.CountActiveByAgentIdsAsync(
            agents.Select(agent => agent.ItemId).ToArray(),
            cancellationToken);
        var liveAfter = _clock.UtcNow - _options.HeartbeatTimeout;
        var available = new List<AgentAvailability>(agents.Count);

        // Only an agent already handling something can be on a call, and below capacity that is only an agent allowed
        // more than one interaction, so the interactions are read for those few alone.
        var agentsOnCall = await GetAgentsOnCallAsync(
            activeCounts.Where(entry => entry.Value > 0).Select(entry => entry.Key).ToArray(),
            cancellationToken);

        foreach (var session in sessions)
        {
            if (AgentRoutingEligibility.GetSessionIneligibility(session, queueId, liveAfter) != AgentRoutingIneligibility.None ||
                !agentsByUserId.TryGetValue(session.UserId, out var agent))
            {
                continue;
            }

            activeCounts.TryGetValue(agent.ItemId, out var activeInteractionCount);

            if (AgentRoutingEligibility.IsAtCapacity(agent, activeInteractionCount) ||
                agentsOnCall.Contains(agent.ItemId))
            {
                continue;
            }

            // Asked last, and so only for agents who pass every other check: it is the one question that goes to the
            // voice provider.
            if (await HasNoOpenPhoneAsync(agent, cancellationToken))
            {
                continue;
            }

            available.Add(new AgentAvailability
            {
                Agent = agent,
                LastHeartbeatUtc = session.LastHeartbeatUtc.Value,
                ActiveInteractionCount = activeInteractionCount,
            });
        }

        return available;
    }

    // An agent the voice provider says has no phone open cannot be rung, so a call given to them is lost: the customer
    // who answered a dialer call is hung up on, and the agent never sees it. When no provider can tell, the agent is
    // routed as before.
    private async Task<bool> HasNoOpenPhoneAsync(AgentProfile agent, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(agent.UserId))
        {
            return false;
        }

        if (!AgentRoutingEligibility.HasNoOpenPhone(await _phoneStatusService.HasOpenPhoneAsync(agent.UserId, cancellationToken)))
        {
            return false;
        }

        await WarnNoPhoneOpenAsync(agent, cancellationToken);

        return true;
    }

    private async Task WarnNoPhoneOpenAsync(AgentProfile agent, CancellationToken cancellationToken)
    {
        if (!_logger.IsEnabled(LogLevel.Warning))
        {
            return;
        }

        var key = $"crestapps:cc:agent-no-phone-open-warned:{_tenantName}:{agent.ItemId}";

        if (await _cache.GetAsync(key, cancellationToken) is not null)
        {
            return;
        }

        await _cache.SetAsync(key, [1], new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = _noPhoneOpenWarningInterval,
        }, cancellationToken);

        _logger.LogWarning(
            "Agent '{AgentId}' (user '{UserId}') is {PresenceStatus} but the voice provider says no phone of theirs is open, so routing gives them no calls until their phone registers. Repeated at most every {IntervalMinutes} minutes while it lasts.",
            agent.ItemId.SanitizeLogValue(),
            agent.UserId.SanitizeLogValue(),
            agent.PresenceStatus,
            _noPhoneOpenWarningInterval.TotalMinutes);
    }

    // A person takes one phone call at a time. Capacity above one is for work that can be juggled -- chats, texts --
    // so an agent allowed several interactions who is already on a voice call is full for routing all the same.
    private async Task<HashSet<string>> GetAgentsOnCallAsync(string[] agentIds, CancellationToken cancellationToken)
    {
        var agentsOnCall = new HashSet<string>(StringComparer.Ordinal);

        if (agentIds.Length == 0)
        {
            return agentsOnCall;
        }

        var interactions = await _interactionManager.GetActiveByAgentIdsAsync(agentIds, cancellationToken);

        foreach (var interaction in interactions)
        {
            if (interaction.Channel == InteractionChannel.Voice && !string.IsNullOrEmpty(interaction.AgentId))
            {
                agentsOnCall.Add(interaction.AgentId);
            }
        }

        return agentsOnCall;
    }
}
