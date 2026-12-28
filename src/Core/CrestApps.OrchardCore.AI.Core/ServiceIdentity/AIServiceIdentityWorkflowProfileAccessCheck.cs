using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.AI.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.AI.Core.ServiceIdentity;

/// <summary>
/// Work that runs as a role runs more than its own settings: a workflow's <c>AICompletionFromProfileTask</c> runs a
/// profile's tools, instructions and deployments and the agents the profile invokes, an
/// <c>AICompletionWithConfigTask</c> runs the agents it names, and every AI run, a post-session task's included, is
/// offered the always-available agents. Someone who may edit such a profile or agent but may not choose the role could
/// otherwise rewrite what runs as the stronger role, so a save that changes what it does is refused while such work
/// reaches it.
/// </summary>
public sealed class AIServiceIdentityWorkflowProfileAccessCheck : IAIProfileCapabilityAccessCheck
{
    /// <summary>
    /// The key of the error this check adds.
    /// </summary>
    public const string ErrorKey = "workflowRole";

    /// <summary>
    /// The name of the workflow task that runs a profile.
    /// </summary>
    public const string ProfileTaskName = "AICompletionFromProfileTask";

    /// <summary>
    /// The name of the workflow task that runs a configuration of its own.
    /// </summary>
    public const string ConfigTaskName = "AICompletionWithConfigTask";

    private const string ProfileIdProperty = "ProfileId";
    private const string InteractionProperty = "Interaction";

    private readonly IServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIServiceIdentityWorkflowProfileAccessCheck"/> class.
    /// </summary>
    /// <param name="services">The services, for the workflow store when the Workflows feature is on.</param>
    public AIServiceIdentityWorkflowProfileAccessCheck(IServiceProvider services)
    {
        _services = services;
    }

    /// <inheritdoc/>
    public async ValueTask CheckAsync(AIProfileCapabilityAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        // A new profile is checked too: a new always-available agent is offered to every AI run at once, and a new agent
        // may take a name that a profile already lists.
        if (context.Current is not null &&
            string.Equals(AIServiceIdentityWork.GetProfileWork(context.Current), AIServiceIdentityWork.GetProfileWork(context.Changed), StringComparison.Ordinal))
        {
            return;
        }

        var locking = await GetLockingWorkAsync(
            context.Changed,
            IsAgent(context.Current) || IsAgent(context.Changed),
            IsAlwaysAvailable(context.Current) || IsAlwaysAvailable(context.Changed),
            context.User,
            cancellationToken);

        if (locking.Count > 0)
        {
            context.Errors[ErrorKey] = [context.Current is null ? GetNewProfileMessage(locking) : GetMessage(locking)];
        }
    }

    /// <summary>
    /// Gets the work that runs a profile as a role the person may not choose: workflow AI tasks that run the profile,
    /// or that run a profile invoking it as an agent or name it as an agent themselves; and, for an always-available
    /// agent, every workflow AI task and post-session task that runs as such a role.
    /// </summary>
    /// <param name="profile">The profile as it is to be saved.</param>
    /// <param name="isAgent">Whether the profile is, or becomes, an agent.</param>
    /// <param name="alwaysAvailable">Whether the profile is, or becomes, an always-available agent.</param>
    /// <param name="person">The person changing the profile.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Each piece of work with its role, such as "workflow 'Escalate' (Support)".</returns>
    public async Task<IReadOnlyList<string>> GetLockingWorkAsync(AIProfile profile, bool isAgent, bool alwaysAvailable, ClaimsPrincipal person, CancellationToken cancellationToken = default)
    {
        var roles = _services.GetService<AIServiceIdentityRoles>();

        if (profile is null || roles is null)
        {
            return [];
        }

        isAgent = isAgent && !string.IsNullOrEmpty(profile.Name);
        var locked = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var invokers = new Dictionary<string, AIProfile>(StringComparer.Ordinal);
        var profileManager = _services.GetService<IAIProfileManager>();
        AIProfile[] agents = null;
        var locking = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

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

        var store = _services.GetService<IWorkflowTypeStore>();
        var workflowTypes = store is null ? null : await store.ListAsync();

        foreach (var workflowType in workflowTypes ?? [])
        {
            foreach (var activity in workflowType.Activities ?? [])
            {
                var isProfileTask = string.Equals(activity?.Name, ProfileTaskName, StringComparison.Ordinal);

                if (!isProfileTask && !string.Equals(activity?.Name, ConfigTaskName, StringComparison.Ordinal))
                {
                    continue;
                }

                string roleName = null;

                foreach (var name in AIServiceIdentityWorkflows.GetRoleNames(activity.Properties))
                {
                    if (await IsLockedAsync(name))
                    {
                        roleName = name;

                        break;
                    }
                }

                if (roleName is null)
                {
                    continue;
                }

                // A direct-config task names its agents itself; a profile task runs the agents its profile invokes.
                var reaches = isAgent && (alwaysAvailable || !isProfileTask && NamesAgent(activity.Properties, profile.Name));

                foreach (var profileId in isProfileTask ? AIServiceIdentityWorkflows.GetTexts(activity.Properties, ProfileIdProperty) : [])
                {
                    reaches = reaches ||
                        string.Equals(profileId, profile.ItemId, StringComparison.Ordinal) ||
                        isAgent && await InvokesAsync(profileId);
                }

                if (reaches)
                {
                    locking.Add($"workflow '{workflowType.Name}' ({roleName})");
                }
            }
        }

        // Post-session tasks are offered the always-available agents too.
        if (isAgent && alwaysAvailable && profileManager is not null)
        {
            foreach (var other in await profileManager.GetAllAsync(cancellationToken) ?? [])
            {
                var roleName = other.GetSettings<AIServiceIdentitySettings>()?.RoleName;

                if (other.GetSettings<AIProfilePostSessionSettings>()?.EnablePostSessionProcessing == true && await IsLockedAsync(roleName))
                {
                    locking.Add($"the post-session tasks of '{other.DisplayText ?? other.Name}' ({roleName})");
                }
            }
        }

        return [.. locking];

        async Task<bool> InvokesAsync(string profileId)
        {
            if (profileManager is null)
            {
                return false;
            }

            if (!invokers.TryGetValue(profileId, out var invoker))
            {
                invoker = await profileManager.FindByIdAsync(profileId, cancellationToken);
                invokers[profileId] = invoker;
            }

            return await ReachesAsync(invoker);
        }

        // An agent runs its own agents, so the work reaches them through every agent on the way.
        async Task<bool> ReachesAsync(AIProfile invoker)
        {
            var pending = new Queue<string>(GetAgentNames(invoker));
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            while (pending.TryDequeue(out var name))
            {
                if (string.Equals(name, profile.Name, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                if (string.IsNullOrWhiteSpace(name) || !visited.Add(name))
                {
                    continue;
                }

                agents ??= [.. await profileManager.GetAsync(AIProfileType.Agent, cancellationToken) ?? []];

                foreach (var nested in GetAgentNames(agents.FirstOrDefault(agent => string.Equals(agent.Name, name, StringComparison.OrdinalIgnoreCase))))
                {
                    pending.Enqueue(nested);
                }
            }

            return false;
        }

        static string[] GetAgentNames(AIProfile source)
            => source is not null && source.TryGet<AgentInvocationMetadata>(out var metadata) ? metadata.Names ?? [] : [];
    }

    /// <summary>
    /// Determines whether a profile is an agent, which other profiles may invoke by its name.
    /// </summary>
    /// <param name="profile">The profile.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public static bool IsAgent(AIProfile profile)
        => profile?.Type == AIProfileType.Agent;

    /// <summary>
    /// Determines whether a profile is an always-available agent, which every AI run is offered.
    /// </summary>
    /// <param name="profile">The profile.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public static bool IsAlwaysAvailable(AIProfile profile)
        => profile?.Type == AIProfileType.Agent &&
            profile.TryGet<AgentMetadata>(out var agent) &&
            agent.Availability == AgentAvailability.AlwaysAvailable;

    /// <summary>
    /// Gets the refusal for a change of a profile that work runs as a role the person may not choose.
    /// </summary>
    /// <param name="locking">The work, with its role.</param>
    /// <returns>The message.</returns>
    public static string GetMessage(IEnumerable<string> locking)
        => $"Work that runs as a role you may not choose uses this profile: {string.Join(", ", locking)}. You can't change its tools, agents, connections, instructions or deployments until that work runs as a visitor or as a role you may choose.";

    /// <summary>
    /// Gets the refusal for a new profile that work running as a role the person may not choose would use.
    /// </summary>
    /// <param name="locking">The work, with its role.</param>
    /// <returns>The message.</returns>
    public static string GetNewProfileMessage(IEnumerable<string> locking)
        => $"Work that runs as a role you may not choose would use this new profile: {string.Join(", ", locking)}. You can't create it as an always-available agent, or under a name that work already calls, until that work runs as a visitor or as a role you may choose.";

    // The direct-config task keeps its settings in a chat interaction, which lists the agents the task offers the model.
    // Like the task's reader, this ignores the case of the property names.
    private static bool NamesAgent(JsonObject properties, string agentName)
        => AIServiceIdentityWorkflows.GetValues(properties, InteractionProperty)
            .OfType<JsonObject>()
            .SelectMany(interaction => AIServiceIdentityWorkflows.GetValues(interaction, nameof(ChatInteraction.AgentNames)))
            .OfType<JsonArray>()
            .SelectMany(names => names)
            .Any(name => name is JsonValue value &&
                value.TryGetValue<string>(out var text) &&
                string.Equals(text?.Trim(), agentName, StringComparison.OrdinalIgnoreCase));
}
