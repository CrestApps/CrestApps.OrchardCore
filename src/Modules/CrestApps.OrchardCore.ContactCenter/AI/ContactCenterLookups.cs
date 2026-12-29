using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.ContactCenter.Reports.Services;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.ContactCenter.AI;

/// <summary>
/// Finds the agents, queues and campaigns a manager names in words, and decides which of them they oversee.
/// </summary>
internal static class ContactCenterLookups
{
    /// <summary>
    /// Finds an agent by user name, display name, name, agent identifier or user identifier.
    /// </summary>
    /// <param name="agents">Every agent.</param>
    /// <param name="text">What the manager called the agent.</param>
    /// <returns>The agent when exactly one matches; otherwise the agents that match, none or several.</returns>
    public static (AgentProfile Agent, IReadOnlyList<AgentProfile> Candidates) FindAgent(IEnumerable<AgentProfile> agents, string text)
    {
        ArgumentNullException.ThrowIfNull(agents);

        if (string.IsNullOrWhiteSpace(text))
        {
            return (null, []);
        }

        var all = agents.Where(agent => agent is not null && !string.IsNullOrEmpty(agent.ItemId)).ToArray();
        var needle = text.Trim();

        var exact = all
            .Where(agent => Names(agent).Any(name => string.Equals(name, needle, StringComparison.OrdinalIgnoreCase)))
            .ToArray();

        if (exact.Length == 1)
        {
            return (exact[0], exact);
        }

        if (exact.Length > 1)
        {
            return (null, exact);
        }

        // A name written without spaces or case, as a manager types it, still finds the agent: "oday ayoub" or "OdayAyoub".
        var squashed = Squash(needle);

        // Text with no letter or digit, such as "?", names nobody: every name would contain its empty form.
        if (squashed.Length == 0)
        {
            return (null, []);
        }

        var loose = all
            .Where(agent => Names(agent).Any(name => Squash(name).Contains(squashed, StringComparison.Ordinal)))
            .ToArray();

        return (loose.Length == 1 ? loose[0] : null, loose);
    }

    /// <summary>
    /// Finds the queues and campaign queues a manager named, among the ones they oversee. A name that matches only queues
    /// they do not oversee finds nothing, like a name that matches no queue at all, so the answer never tells that such a
    /// queue exists.
    /// </summary>
    /// <param name="services">The services of the request.</param>
    /// <param name="user">The caller.</param>
    /// <param name="text">The queue's or campaign's name or identifier.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The identifiers of the queues that match. A campaign is named by its virtual campaign queue identifier.</returns>
    public static async Task<IReadOnlyList<string>> FindOverseenQueueIdsAsync(IServiceProvider services, ClaimsPrincipal user, string text, CancellationToken cancellationToken)
    {
        var matches = await FindQueueIdsAsync(services, text, cancellationToken);
        var overseen = await OverseenAsync(services, user, matches, cancellationToken);

        return [.. matches.Where(overseen.Contains)];
    }

    /// <summary>
    /// Gets the agents a person may be told about: the ones entitled to or signed in to a queue or campaign the person
    /// oversees, and the ones who are in none, which is itself something a supervisor needs to see.
    /// </summary>
    /// <param name="services">The services of the request.</param>
    /// <param name="user">The caller.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The agents.</returns>
    public static async Task<IReadOnlyList<AgentProfile>> GetVisibleAgentsAsync(IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);

        var agents = (await services.GetRequiredService<IAgentProfileManager>().GetAllAsync(cancellationToken) ?? [])
            .Where(agent => agent is not null && !string.IsNullOrEmpty(agent.ItemId))
            .ToArray();
        var overseen = await OverseenAsync(services, user, agents.SelectMany(AgentAvailabilityDiagnostics.GetQueueIds), cancellationToken);

        return [.. agents.Where(agent => IsVisible(agent, overseen))];
    }

    /// <summary>
    /// Determines whether a person may be told about an agent, as <see cref="GetVisibleAgentsAsync"/> does.
    /// </summary>
    /// <param name="agent">The agent.</param>
    /// <param name="overseen">The queues and campaign queues the person oversees.</param>
    /// <returns><see langword="true"/> when they may.</returns>
    public static bool IsVisible(AgentProfile agent, IReadOnlySet<string> overseen)
    {
        ArgumentNullException.ThrowIfNull(overseen);

        var queueIds = AgentAvailabilityDiagnostics.GetQueueIds(agent);

        return queueIds.Count == 0 || queueIds.Any(overseen.Contains);
    }

    /// <summary>
    /// Says that nothing the person oversees matches. It is the same for a name that no queue has and for one of a queue
    /// they do not oversee.
    /// </summary>
    /// <param name="text">What the manager called the queue or campaign, or <see langword="null"/> when they named none.</param>
    /// <returns>The sentence.</returns>
    public static string DescribeNoQueue(string text)
        => text is null
            ? "You don't oversee any queue or campaign, so there is nothing to show. An administrator can add queues and campaigns to your agent entitlements."
            : $"You don't oversee any queue or campaign that matches '{text}'. Use the configuration tool to list the ones you oversee.";

    /// <summary>
    /// Says which agents an ambiguous name could mean.
    /// </summary>
    /// <param name="text">What the manager called the agent.</param>
    /// <param name="candidates">The agents that match, all of whom the person may be told about.</param>
    /// <returns>The sentence.</returns>
    public static string DescribeCandidates(string text, IReadOnlyList<AgentProfile> candidates)
        => $"More than one agent matches '{text}': {string.Join(", ", candidates.Take(10).Select(candidate => $"{NameOf(candidate)} ({candidate.ItemId})"))}. Ask again with the exact user name or id.";

    private static async Task<IReadOnlyList<string>> FindQueueIdsAsync(IServiceProvider services, string text, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var needle = text.Trim();
        var ids = new List<string>();

        foreach (var queue in await services.GetRequiredService<IActivityQueueManager>().GetAllAsync(cancellationToken) ?? [])
        {
            if (queue is not null && (string.Equals(queue.ItemId, needle, StringComparison.OrdinalIgnoreCase) ||
                (queue.Name?.Contains(needle, StringComparison.OrdinalIgnoreCase) ?? false)))
            {
                ids.Add(queue.ItemId);
            }
        }

        if (services.GetService<ICatalogManager<OmnichannelCampaign>>() is { } campaigns)
        {
            foreach (var campaign in await campaigns.GetAllAsync(cancellationToken) ?? [])
            {
                if (campaign is not null && (string.Equals(campaign.ItemId, needle, StringComparison.OrdinalIgnoreCase) ||
                    (campaign.DisplayText?.Contains(needle, StringComparison.OrdinalIgnoreCase) ?? false)))
                {
                    ids.Add(ContactCenterConstants.CampaignQueue.CreateId(campaign.ItemId));
                }
            }
        }

        return ids;
    }

    /// <summary>
    /// Reads the queues and campaign queues the caller oversees, exactly as the live dashboard decides it. A caller without
    /// an agent entitlement record, such as an API key, oversees none.
    /// </summary>
    /// <param name="services">The services of the request.</param>
    /// <param name="user">The caller, or <see langword="null"/> for nobody.</param>
    /// <param name="queueIds">The queues to check.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The queues among <paramref name="queueIds"/> that the person oversees.</returns>
    public static async Task<IReadOnlySet<string>> OverseenAsync(
        IServiceProvider services,
        ClaimsPrincipal user,
        IEnumerable<string> queueIds,
        CancellationToken cancellationToken)
    {
        var overseen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var userId = user?.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId))
        {
            return overseen;
        }

        var authorization = services.GetRequiredService<ISupervisorQueueAuthorizationService>();

        foreach (var queueId in queueIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (await authorization.IsAuthorizedAsync(user, userId, queueId, cancellationToken))
            {
                overseen.Add(queueId);
            }
        }

        return overseen;
    }

    /// <summary>
    /// Gets the queues whose supervisors may see a piece of work, as the live dashboard decides it: the queues and campaign
    /// queues the work is in or, for work in no queue at all, the queues its agent is signed in to, as with an agent's own
    /// phone call. Work with no queue and no agent has none, so nobody is shown it.
    /// </summary>
    /// <param name="queueIds">The queues and campaign queues the work is in. An empty identifier is no queue.</param>
    /// <param name="agents">The agents the work is reserved for, assigned to or handled by.</param>
    /// <returns>The queue identifiers, each once. A person may see the work when they oversee one of them.</returns>
    public static IReadOnlyList<string> GetOversightQueueIds(IEnumerable<string> queueIds, IEnumerable<AgentProfile> agents)
    {
        ArgumentNullException.ThrowIfNull(queueIds);
        ArgumentNullException.ThrowIfNull(agents);

        var queues = queueIds
            .Where(queueId => !string.IsNullOrWhiteSpace(queueId))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return queues.Length > 0
            ? queues
            : [.. agents
                .Where(agent => agent is not null)
                .SelectMany(AgentAvailabilityDiagnostics.GetSignedInQueueIds)
                .Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// Reads the name of every stored queue and every campaign's virtual queue.
    /// </summary>
    /// <param name="services">The services of the request.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The names by queue identifier. A campaign is named by its virtual campaign queue identifier.</returns>
    public static async Task<Dictionary<string, string>> ReadQueueNamesAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);

        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var queue in await services.GetRequiredService<IActivityQueueManager>().GetAllAsync(cancellationToken) ?? [])
        {
            if (queue is not null && !string.IsNullOrEmpty(queue.ItemId))
            {
                names[queue.ItemId] = string.IsNullOrWhiteSpace(queue.Name) ? queue.ItemId : queue.Name;
            }
        }

        // A campaign is a queue of its own that is never stored, so every campaign is a candidate: one with work pending and
        // nobody signed in is exactly the one to explain.
        if (services.GetService<ICatalogManager<OmnichannelCampaign>>() is { } campaigns)
        {
            foreach (var campaign in await campaigns.GetAllAsync(cancellationToken) ?? [])
            {
                if (campaign is not null && !string.IsNullOrEmpty(campaign.ItemId))
                {
                    names[ContactCenterConstants.CampaignQueue.CreateId(campaign.ItemId)] =
                        string.IsNullOrWhiteSpace(campaign.DisplayText) ? campaign.ItemId : campaign.DisplayText;
                }
            }
        }

        return names;
    }

    /// <summary>
    /// Counts the agents signed in to a queue or campaign, how many of them are Available and how many are at work.
    /// </summary>
    /// <param name="agents">Every agent.</param>
    /// <param name="queueId">The queue or campaign queue identifier.</param>
    /// <returns>How many agents are signed in, how many are Available, and how many hold an offer, are on a call or are in
    /// after-call work.</returns>
    public static (int SignedIn, int Available, int Busy) CountAgents(IEnumerable<AgentProfile> agents, string queueId)
    {
        var signedIn = agents
            .Where(agent => AgentAvailabilityDiagnostics.GetSignedInQueueIds(agent).Contains(queueId, StringComparer.OrdinalIgnoreCase))
            .ToArray();

        return (
            signedIn.Length,
            signedIn.Count(agent => agent.PresenceStatus == AgentPresenceStatus.Available),
            signedIn.Count(agent => agent.PresenceStatus is AgentPresenceStatus.Reserved or AgentPresenceStatus.Busy or AgentPresenceStatus.WrapUp));
    }

    /// <summary>
    /// Gets the name to show for an agent.
    /// </summary>
    /// <param name="agent">The agent.</param>
    /// <returns>Their display name, user name or name.</returns>
    public static string NameOf(AgentProfile agent)
        => !string.IsNullOrWhiteSpace(agent.DisplayName) ? agent.DisplayName : agent.UserName ?? agent.Name ?? agent.ItemId;

    private static IEnumerable<string> Names(AgentProfile agent)
        => new[] { agent.UserName, agent.DisplayName, agent.Name, agent.ItemId, agent.UserId }.Where(name => !string.IsNullOrWhiteSpace(name));

    private static string Squash(string value)
        => new([.. value.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant)]);
}
