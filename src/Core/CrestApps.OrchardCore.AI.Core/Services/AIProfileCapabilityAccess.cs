using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// The rule of the profile editors for every other way to change a profile's tools, tool instances and agents, those of
/// its post-session tasks included: the AI profiles API and the AI tools that save, restore or set a profile's
/// capabilities. A caller changes only what they may pick. A change to anything else is refused, not dropped, and what the
/// change leaves alone stays.
/// </summary>
/// <remarks>
/// A name is refused when it is added and the caller may not pick it, or when it is removed and it can be picked, but not
/// by the caller. Removing a deleted tool instance or agent is allowed. Removing a tool that can't be picked at all, such as
/// the tool of a feature that is off, is allowed only to a caller who may pick every tool, as in the editors.
/// </remarks>
public static class AIProfileCapabilityAccess
{
    /// <summary>
    /// The key of the errors about tools.
    /// </summary>
    public const string ToolsKey = "tools";

    /// <summary>
    /// The key of the errors about tool instances.
    /// </summary>
    public const string ToolInstancesKey = "toolInstances";

    /// <summary>
    /// The key of the errors about agents.
    /// </summary>
    public const string AgentsKey = "agents";

    /// <summary>
    /// Checks a change of a profile's tools, tool instances and agents for a caller, and every capability a registered
    /// <see cref="IAIProfileCapabilityAccessCheck"/> owns, such as MCP and A2A connections.
    /// </summary>
    /// <param name="services">The services to resolve the evaluator, the tool instances, the tools and the profiles from.</param>
    /// <param name="current">The profile before the change, or <see langword="null"/> for a new profile.</param>
    /// <param name="changed">The profile after the change.</param>
    /// <param name="user">The caller, or <see langword="null"/> for a call nobody makes, who may pick only what anyone may.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refused names by kind (<see cref="ToolsKey"/>, <see cref="ToolInstancesKey"/>, <see cref="AgentsKey"/>); empty when the change is allowed.</returns>
    public static async Task<Dictionary<string, string[]>> CheckAsync(
        IServiceProvider services,
        AIProfile current,
        AIProfile changed,
        ClaimsPrincipal user,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);

        var errors = await CheckAsync(
            current,
            changed,
            user,
            services.GetRequiredService<IAIToolAccessEvaluator>(),
            services.GetService<IAIToolInstanceAccessor>(),
            services.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value,
            services.GetRequiredService<IAIProfileManager>(),
            services.GetRequiredService<IAuthorizationService>(),
            services,
            cancellationToken);

        await CheckOwnedCapabilitiesAsync(services, current, changed, user, errors, cancellationToken);

        return errors;
    }

    /// <summary>
    /// Adds the errors of the capabilities other modules own, such as MCP and A2A connections, through every registered
    /// <see cref="IAIProfileCapabilityAccessCheck"/>.
    /// </summary>
    /// <param name="services">The services the checks are resolved from, or <see langword="null"/> for none.</param>
    /// <param name="current">The profile before the change, or <see langword="null"/> for a new profile.</param>
    /// <param name="changed">The profile after the change.</param>
    /// <param name="user">The caller.</param>
    /// <param name="errors">The errors by capability, which the checks add to.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public static async Task CheckOwnedCapabilitiesAsync(
        IServiceProvider services,
        AIProfile current,
        AIProfile changed,
        ClaimsPrincipal user,
        IDictionary<string, string[]> errors,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(changed);
        ArgumentNullException.ThrowIfNull(errors);

        if (services is null)
        {
            return;
        }

        var context = new AIProfileCapabilityAccessContext(current, changed, user, errors);

        foreach (var check in services.GetServices<IAIProfileCapabilityAccessCheck>())
        {
            await check.CheckAsync(context, cancellationToken);
        }
    }

    /// <summary>
    /// Checks a change of a profile's tools, tool instances and agents for a caller.
    /// </summary>
    /// <param name="current">The profile before the change, or <see langword="null"/> for a new profile.</param>
    /// <param name="changed">The profile after the change.</param>
    /// <param name="user">The caller.</param>
    /// <param name="toolAccessEvaluator">Decides who may pick a tool or a tool instance.</param>
    /// <param name="toolInstanceAccessor">The tool instances, or <see langword="null"/> when the feature is off.</param>
    /// <param name="toolDefinitions">The registered tools.</param>
    /// <param name="profileManager">The profiles, for the agents.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="services">
    /// The services, for the access gate that decides who may pick an agent by its own rule, or <see langword="null"/>
    /// when no agent may be added or removed.
    /// </param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refused names by kind; empty when the change is allowed.</returns>
    public static async Task<Dictionary<string, string[]>> CheckAsync(
        AIProfile current,
        AIProfile changed,
        ClaimsPrincipal user,
        IAIToolAccessEvaluator toolAccessEvaluator,
        IAIToolInstanceAccessor toolInstanceAccessor,
        AIToolDefinitionOptions toolDefinitions,
        IAIProfileManager profileManager,
        IAuthorizationService authorizationService,
        IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(changed);
        ArgumentNullException.ThrowIfNull(toolAccessEvaluator);
        ArgumentNullException.ThrowIfNull(toolDefinitions);
        ArgumentNullException.ThrowIfNull(profileManager);
        ArgumentNullException.ThrowIfNull(authorizationService);

        var errors = new Dictionary<string, string[]>();

        var pickableTools = (await toolAccessEvaluator.GetPickableToolsAsync(user, toolDefinitions)).Keys;
        var selectableTools = toolDefinitions.GetSelectableToolNames();
        var mayRemoveUnavailableTools = await authorizationService.MayRemoveUnavailableToolsAsync(user);

        // The tools of the post-session work run after the session with no user, so they follow the same rule.
        var tools = Union(
            GetUnpickableTools(AIProfileToolNames.Session),
            GetUnpickableTools(AIProfileToolNames.PostSession));

        if (tools.Length > 0)
        {
            errors[ToolsKey] = [$"These tools can't be added or removed with your access: {string.Join(", ", tools)}."];
        }

        var instances = toolInstanceAccessor is null
            ? []
            : await toolInstanceAccessor.GetAllInstancesAsync(cancellationToken) ?? [];
        var pickableInstances = new List<string>();

        foreach (var instance in instances)
        {
            if (await toolAccessEvaluator.IsAuthorizedAsync(user, instance.GetFunctionName()))
            {
                pickableInstances.Add(instance.Name);
            }
        }

        var refusedInstances = Union(
            GetUnpickableInstances(profile => profile.GetOrCreate<AIToolInstanceMetadata>().ToolInstanceNames),
            GetUnpickableInstances(AIProfileToolNames.PostSessionInstances));

        if (refusedInstances.Length > 0)
        {
            errors[ToolInstancesKey] = [$"These tool instances can't be added or removed with your access: {string.Join(", ", refusedInstances)}."];
        }

        // The rule of the agent checkboxes: an on-demand agent other than the profile itself, which the caller may pick by
        // the agent's own rule.
        var agents = (await profileManager.GetAsync(AIProfileType.Agent, cancellationToken) ?? [])
            .Where(agent => !string.Equals(agent.Name, changed.Name, StringComparison.OrdinalIgnoreCase))
            .Where(agent => agent.GetOrCreate<AgentMetadata>()?.Availability != AgentAvailability.AlwaysAvailable)
            .ToArray();

        var usableAgents = new List<string>();

        foreach (var agent in agents)
        {
            if (await AIAgentPicking.MayPickAsync(services, user, agent, cancellationToken))
            {
                usableAgents.Add(agent.Name);
            }
        }

        var refusedAgents = Unpickable(
            current?.GetOrCreate<AgentInvocationMetadata>().Names,
            changed.GetOrCreate<AgentInvocationMetadata>().Names,
            usableAgents,
            agents.Select(agent => agent.Name),
            mayRemoveUnknown: true);

        if (refusedAgents.Length > 0)
        {
            errors[AgentsKey] = [$"These agents can't be added or removed with your access: {string.Join(", ", refusedAgents)}."];
        }

        return errors;

        string[] GetUnpickableTools(Func<AIProfile, IEnumerable<string>> read)
            => Unpickable(
                current is null ? null : Resolve(read(current), toolDefinitions),
                Resolve(read(changed), toolDefinitions),
                pickableTools,
                selectableTools,
                mayRemoveUnavailableTools);

        string[] GetUnpickableInstances(Func<AIProfile, IEnumerable<string>> read)
            => Unpickable(
                current is null ? null : read(current),
                read(changed),
                pickableInstances,
                instances.Select(instance => instance.Name),
                mayRemoveUnknown: true);
    }

    /// <summary>
    /// Writes the refused names as one sentence for an AI tool's answer.
    /// </summary>
    /// <param name="errors">The refused names, from <c>CheckAsync</c>.</param>
    /// <returns>The sentence, or <see langword="null"/> when nothing was refused.</returns>
    public static string ToRefusal(Dictionary<string, string[]> errors)
        => errors is { Count: > 0 }
            ? "Nothing was changed: " + string.Join(" ", errors.Values.SelectMany(messages => messages)) + " Change the profile on its admin page as someone who may pick them."
            : null;

    private static string[] Union(string[] first, string[] second)
        => [.. first.Union(second, StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];

    private static string[] Unpickable(IEnumerable<string> before, IEnumerable<string> after, IEnumerable<string> pickable, IEnumerable<string> known, bool mayRemoveUnknown)
    {
        var beforeNames = new HashSet<string>(before ?? [], StringComparer.OrdinalIgnoreCase);
        var afterNames = new HashSet<string>(after ?? [], StringComparer.OrdinalIgnoreCase);
        var pickableNames = new HashSet<string>(pickable ?? [], StringComparer.OrdinalIgnoreCase);
        var knownNames = new HashSet<string>(known ?? [], StringComparer.OrdinalIgnoreCase);

        var added = afterNames.Where(name => !beforeNames.Contains(name) && !pickableNames.Contains(name));
        var removed = beforeNames.Where(name => !afterNames.Contains(name) && !pickableNames.Contains(name) && (knownNames.Contains(name) || !mayRemoveUnknown));

        return [.. added.Concat(removed).Order(StringComparer.OrdinalIgnoreCase)];
    }

    private static IEnumerable<string> Resolve(IEnumerable<string> names, AIToolDefinitionOptions toolDefinitions)
        => (names ?? []).Where(name => !string.IsNullOrEmpty(name)).Select(toolDefinitions.ResolveToolName);
}
