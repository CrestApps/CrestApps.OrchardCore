using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Settings;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.AI.Core.ServiceIdentity;

/// <summary>
/// Work that runs as a role also trusts the records its profile names: the deployment that answers it, the provider
/// connection that deployment sends its prompts to, and the tool instances it calls. Whoever controls one of them reads
/// what the work reads and can ask for the role's tools. So a person who may not choose the role can't change such a
/// record, create one under a name the work already uses, or move a site default the work falls back to. A deployment
/// can't be deleted either: the work would go on with the next one, which may be the person's own.
/// </summary>
public sealed class AIServiceIdentityRecordLock
{
    private const string ProfileIdProperty = "ProfileId";

    private const string InteractionProperty = "Interaction";

    private readonly IServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIServiceIdentityRecordLock"/> class.
    /// </summary>
    /// <param name="services">The services, for the workflows when their feature is on, the profiles and the deployments.</param>
    public AIServiceIdentityRecordLock(IServiceProvider services)
    {
        _services = services;
    }

    /// <summary>
    /// Gets the work that uses a record and runs as a role the person may not choose, when the person changes what the
    /// record does.
    /// </summary>
    /// <param name="before">The record before the change, or <see langword="null"/> for a new one, which may take a name the work already uses.</param>
    /// <param name="after">The record as it is to be saved, or <see langword="null"/> when it is to be deleted.</param>
    /// <param name="person">The person changing it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Each piece of work with its role, such as "workflow 'Escalate' (Support)"; empty when the change is allowed.</returns>
    public async Task<IReadOnlyList<string>> GetLockingWorkAsync(AIServiceIdentityRecord before, AIServiceIdentityRecord after, ClaimsPrincipal person, CancellationToken cancellationToken = default)
    {
        if (before is null)
        {
            ArgumentNullException.ThrowIfNull(after);
        }

        if (before == after)
        {
            return [];
        }

        // A renamed record leaves the work that used its old name without it, and joins the work that uses its new one.
        var records = new[] { before, after }.OfType<AIServiceIdentityRecord>().ToArray();

        return await FindAsync(person, async reach => records[0].Kind switch
        {
            AIServiceIdentityRecordKind.ToolInstance => records.Any(record => record.IsIn(reach.ToolInstanceNames)),
            AIServiceIdentityRecordKind.Deployment => await GetDeploymentsAsync(reach, cancellationToken) is var deployments &&
                (deployments.IsAnyNew || records.Any(record => record.IsIn(deployments.Names))),
            _ => (await GetDeploymentsAsync(reach, cancellationToken)).ConnectionNames is var names && records.Any(record => record.IsIn(names)),
        }, cancellationToken);
    }

    /// <summary>
    /// Gets the work that uses the site's default chat or utility deployment, because it names none or one that isn't there,
    /// and that runs as a role the person may not choose.
    /// </summary>
    /// <param name="slots">The slots whose default changes, from <see cref="AIDeploymentSlotNames"/>.</param>
    /// <param name="person">The person changing the default.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Each piece of work with its role; empty when the change is allowed.</returns>
    public Task<IReadOnlyList<string>> GetLockingWorkForDefaultsAsync(IReadOnlyCollection<string> slots, ClaimsPrincipal person, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(slots);

        return slots.Count == 0
            ? Task.FromResult<IReadOnlyList<string>>([])
            : FindAsync(person, async reach => (await GetDeploymentsAsync(reach, cancellationToken)).DefaultSlots.Overlaps(slots), cancellationToken);
    }

    /// <summary>
    /// Gets the refusal of a change, for an AI tool's answer.
    /// </summary>
    /// <param name="locking">The work, with its role.</param>
    /// <returns>The message.</returns>
    public static string GetMessage(IEnumerable<string> locking)
        => $"Work that runs as a role you may not choose uses this: {string.Join(", ", locking)}. It can't be changed until that work runs as a visitor or as a role you may choose.";

    private async Task<IReadOnlyList<string>> FindAsync(ClaimsPrincipal person, Func<Reach, Task<bool>> uses, CancellationToken cancellationToken)
    {
        var locking = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

        await foreach (var (description, reach) in GetLockedWorkAsync(person, cancellationToken))
        {
            if (!locking.Contains(description) && await uses(reach))
            {
                locking.Add(description);
            }
        }

        return [.. locking];
    }

    private async IAsyncEnumerable<(string Description, Reach Reach)> GetLockedWorkAsync(ClaimsPrincipal person, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var roles = _services.GetService<AIServiceIdentityRoles>();
        var profileManager = _services.GetService<IAIProfileManager>();

        if (roles is null || profileManager is null)
        {
            yield break;
        }

        var locked = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var store = _services.GetService<IWorkflowTypeStore>();

        foreach (var workflowType in (store is null ? null : await store.ListAsync()) ?? [])
        {
            foreach (var activity in workflowType.Activities ?? [])
            {
                var isProfileTask = string.Equals(activity?.Name, AIServiceIdentityWorkflowProfileAccessCheck.ProfileTaskName, StringComparison.Ordinal);

                if (!isProfileTask && !string.Equals(activity?.Name, AIServiceIdentityWorkflowProfileAccessCheck.ConfigTaskName, StringComparison.Ordinal))
                {
                    continue;
                }

                var roleName = await FindLockedAsync(AIServiceIdentityWorkflows.GetRoleNames(activity.Properties));

                if (roleName is null)
                {
                    continue;
                }

                var reach = new Reach();

                if (isProfileTask)
                {
                    foreach (var profileId in AIServiceIdentityWorkflows.GetTexts(activity.Properties, ProfileIdProperty))
                    {
                        await AddAsync(reach, await profileManager.FindByIdAsync(profileId, cancellationToken), profileManager, cancellationToken);
                    }
                }
                else
                {
                    foreach (var interaction in AIServiceIdentityWorkflows.GetValues(activity.Properties, InteractionProperty).DefaultIfEmpty())
                    {
                        await AddAsync(reach, interaction, profileManager, cancellationToken);
                    }
                }

                yield return ($"workflow '{workflowType.Name}' ({roleName})", reach);
            }
        }

        foreach (var profile in await profileManager.GetAllAsync(cancellationToken) ?? [])
        {
            var roleName = profile.GetSettings<AIServiceIdentitySettings>()?.RoleName;

            if (profile.GetSettings<AIProfilePostSessionSettings>() is not { EnablePostSessionProcessing: true } postSession || !await IsLockedAsync(roleName))
            {
                continue;
            }

            var reach = new Reach();
            reach.AddDeployments(profile.ChatDeploymentName, profile.UtilityDeploymentName);
            reach.ToolInstanceNames.UnionWith((postSession.ToolInstanceNames ?? []).Where(name => !string.IsNullOrWhiteSpace(name)));
            await AddAgentsAsync(reach, [], profileManager, cancellationToken);

            yield return ($"the post-session tasks of '{profile.DisplayText ?? profile.Name}' ({roleName})", reach);
        }

        async Task<string> FindLockedAsync(IEnumerable<string> roleNames)
        {
            foreach (var roleName in roleNames)
            {
                if (await IsLockedAsync(roleName))
                {
                    return roleName;
                }
            }

            return null;
        }

        async Task<bool> IsLockedAsync(string roleName)
        {
            if (string.IsNullOrEmpty(roleName))
            {
                return false;
            }

            if (!locked.TryGetValue(roleName, out var isLocked))
            {
                isLocked = await roles.IsUsableAsync(roleName) && !await roles.CanChooseAsync(person, roleName);
                locked[roleName] = isLocked;
            }

            return isLocked;
        }
    }

    private static async Task AddAsync(Reach reach, AIProfile profile, IAIProfileManager profileManager, CancellationToken cancellationToken)
    {
        if (profile is null)
        {
            return;
        }

        AddProfile(reach, profile);
        await AddAgentsAsync(reach, GetAgentNames(profile), profileManager, cancellationToken);
    }

    // The configuration a direct-config task holds itself, a chat interaction.
    private static async Task AddAsync(Reach reach, JsonNode configuration, IAIProfileManager profileManager, CancellationToken cancellationToken)
    {
        var interaction = configuration as JsonObject;

        foreach (var chatName in AIServiceIdentityWorkflows.GetTexts(interaction, nameof(ChatInteraction.ChatDeploymentName)).DefaultIfEmpty())
        {
            foreach (var utilityName in AIServiceIdentityWorkflows.GetTexts(interaction, nameof(ChatInteraction.UtilityDeploymentName)).DefaultIfEmpty())
            {
                reach.AddDeployments(chatName, utilityName);
            }
        }

        reach.ToolInstanceNames.UnionWith(ReadNames(interaction, nameof(AIToolInstanceMetadata.ToolInstanceNames)));
        await AddAgentsAsync(reach, ReadNames(interaction, nameof(ChatInteraction.AgentNames)), profileManager, cancellationToken);
    }

    // Agents run on their own deployments with their own tool instances, and so do the agents they call. Every AI run is
    // offered the always-available ones too.
    private static async Task AddAgentsAsync(Reach reach, IEnumerable<string> agentNames, IAIProfileManager profileManager, CancellationToken cancellationToken)
    {
        var agents = (await profileManager.GetAsync(AIProfileType.Agent, cancellationToken) ?? []).ToArray();
        var pending = new Queue<string>(agentNames
            .Concat(agents.Where(AIServiceIdentityWorkflowProfileAccessCheck.IsAlwaysAvailable).Select(agent => agent.Name)));
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        while (pending.TryDequeue(out var name))
        {
            if (string.IsNullOrWhiteSpace(name) || !visited.Add(name.Trim()))
            {
                continue;
            }

            var agent = agents.FirstOrDefault(agent => string.Equals(agent.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

            if (agent is null)
            {
                continue;
            }

            AddProfile(reach, agent);

            foreach (var nested in GetAgentNames(agent))
            {
                pending.Enqueue(nested);
            }
        }
    }

    private static void AddProfile(Reach reach, AIProfile profile)
    {
        reach.AddDeployments(profile.ChatDeploymentName, profile.UtilityDeploymentName);

        if (profile.TryGet<AIToolInstanceMetadata>(out var instances))
        {
            reach.ToolInstanceNames.UnionWith((instances.ToolInstanceNames ?? []).Where(name => !string.IsNullOrWhiteSpace(name)));
        }
    }

    private static string[] GetAgentNames(AIProfile profile)
        => profile.TryGet<AgentInvocationMetadata>(out var agents) ? agents.Names ?? [] : [];

    // Follows the deployment manager step by step: the deployment the work names, the site's default, the same for the chat
    // slot when the work asks for the utility one, and at last the first deployment that fits. Every name on the way counts,
    // also one no deployment has, because a new deployment could take it.
    private async Task<ReachedDeployments> GetDeploymentsAsync(Reach reach, CancellationToken cancellationToken)
    {
        if (reach.Deployments is { } known)
        {
            return known;
        }

        var reached = reach.Deployments = new ReachedDeployments();

        if (_services.GetService<IAIDeploymentManager>() is not { } manager)
        {
            return reached;
        }

        var settings = _services.GetService<ISiteService>() is { } siteService
            ? await siteService.GetSettingsAsync<DefaultAIDeploymentSettings>()
            : null;
        var all = (await manager.GetAllAsync(cancellationToken) ?? []).ToArray();

        foreach (var (chatName, utilityName) in reach.DeploymentNames)
        {
            var chat = (Slot: AIDeploymentSlotNames.Chat, Name: chatName, Default: settings?.DefaultChatDeploymentName);
            var utility = (Slot: AIDeploymentSlotNames.Utility, Name: utilityName, Default: settings?.DefaultUtilityDeploymentName);

            AddReached(reached, all, [chat], await manager.ResolveSlotAsync(AIDeploymentSlotNames.Chat, chatName, cancellationToken: cancellationToken));
            AddReached(reached, all, [utility, chat], await manager.ResolveSlotAsync(
                AIDeploymentSlotNames.Utility,
                utilityName,
                fallbackDeploymentNames: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    [AIDeploymentSlotNames.Chat] = chatName,
                },
                cancellationToken: cancellationToken));
        }

        reached.ConnectionNames.UnionWith(all
            .Where(deployment => IsNamed(deployment, reached.Names) && !string.IsNullOrWhiteSpace(deployment.ConnectionName))
            .Select(deployment => deployment.ConnectionName.Trim()));

        return reached;
    }

    private static void AddReached(ReachedDeployments reached, AIDeployment[] all, (string Slot, string Name, string Default)[] steps, AIDeployment resolved)
    {
        foreach (var (slot, name, defaultName) in steps)
        {
            if (IsFoundBy(name))
            {
                return;
            }

            reached.DefaultSlots.Add(slot);

            if (IsFoundBy(defaultName))
            {
                return;
            }
        }

        // The first one that fits, in the manager's order. One before it that doesn't fit now would take its place when it is
        // changed so that it does.
        foreach (var deployment in all)
        {
            Add(deployment);

            if (resolved is not null && string.Equals(deployment.ItemId, resolved.ItemId, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
        }

        // None fits, so the work would start to use the next one that is created.
        if (resolved is null)
        {
            reached.IsAnyNew = true;
        }
        else
        {
            Add(resolved);
        }

        bool IsFoundBy(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return false;
            }

            reached.Names.Add(name.Trim());

            if (resolved is null || !IsNamed(resolved, [name.Trim()]))
            {
                return false;
            }

            Add(resolved);

            return true;
        }

        void Add(AIDeployment deployment)
        {
            reached.Names.UnionWith(new[] { deployment.ItemId, deployment.Name }.Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value.Trim()));
        }
    }

    private static bool IsNamed(AIDeployment deployment, IEnumerable<string> names)
        => names.Any(name =>
            string.Equals(deployment.Name?.Trim(), name, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(deployment.ItemId, name, StringComparison.OrdinalIgnoreCase));

    // The names listed under a property at any depth: a chat interaction keeps them in its metadata.
    private static IEnumerable<string> ReadNames(JsonNode node, string name)
    {
        if (node is JsonArray items)
        {
            return items.SelectMany(item => ReadNames(item, name));
        }

        return node is not JsonObject json
            ? []
            : json.SelectMany(property => string.Equals(property.Key, name, StringComparison.OrdinalIgnoreCase) && property.Value is JsonArray names
                ? names.Select(item => item is JsonValue value && value.TryGetValue<string>(out var text) ? text : null).Where(text => !string.IsNullOrWhiteSpace(text))
                : ReadNames(property.Value, name));
    }

    /// <summary>
    /// What one piece of work reaches.
    /// </summary>
    private sealed class Reach
    {
        /// <summary>
        /// The chat and the utility deployment each profile the work runs names; no name when it leaves one to the site.
        /// </summary>
        public HashSet<(string Chat, string Utility)> DeploymentNames { get; } = [];

        public HashSet<string> ToolInstanceNames { get; } = new(StringComparer.OrdinalIgnoreCase);

        public ReachedDeployments Deployments { get; set; }

        public void AddDeployments(string chatName, string utilityName)
            => DeploymentNames.Add((Normalize(chatName), Normalize(utilityName)));

        private static string Normalize(string name)
            => string.IsNullOrWhiteSpace(name) ? null : name.Trim();
    }

    /// <summary>
    /// The deployments one piece of work ends up with.
    /// </summary>
    private sealed class ReachedDeployments
    {
        /// <summary>
        /// The names and ids that decide which deployment answers.
        /// </summary>
        public HashSet<string> Names { get; } = new(StringComparer.OrdinalIgnoreCase);

        public HashSet<string> ConnectionNames { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// The slots whose site default the work asks for.
        /// </summary>
        public HashSet<string> DefaultSlots { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Whether no deployment fits, so that any new or changed one could.
        /// </summary>
        public bool IsAnyNew { get; set; }
    }
}
