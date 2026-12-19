using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.AI.Core.ServiceIdentity;

/// <summary>
/// A workflow's <c>AICompletionFromProfileTask</c> runs a profile's tools, instructions and deployments as the role the
/// task names. Someone who may edit the profile but may not choose that role could otherwise rewrite what the workflow
/// runs as the stronger role, so a profile save that changes what it does is refused while such a workflow runs it.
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

    private const string ProfileIdProperty = "ProfileId";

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

        if (context.Current is null ||
            string.Equals(AIServiceIdentityWork.GetProfileWork(context.Current), AIServiceIdentityWork.GetProfileWork(context.Changed), StringComparison.Ordinal))
        {
            return;
        }

        var locking = await GetLockingWorkflowsAsync(context.Current.ItemId, context.User);

        if (locking.Count > 0)
        {
            context.Errors[ErrorKey] = [GetMessage(locking)];
        }
    }

    /// <summary>
    /// Gets the workflows that run a profile as a role the person may not choose.
    /// </summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="person">The person changing the profile.</param>
    /// <returns>Each workflow with its role, as "workflow (role)".</returns>
    public async Task<IReadOnlyList<string>> GetLockingWorkflowsAsync(string profileId, ClaimsPrincipal person)
    {
        var store = _services.GetService<IWorkflowTypeStore>();
        var roles = _services.GetService<AIServiceIdentityRoles>();

        if (store is null || roles is null || string.IsNullOrEmpty(profileId))
        {
            return [];
        }

        var locking = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var workflowType in await store.ListAsync() ?? [])
        {
            foreach (var activity in workflowType.Activities ?? [])
            {
                if (!string.Equals(activity?.Name, ProfileTaskName, StringComparison.Ordinal) ||
                    !string.Equals(Read(activity.Properties, ProfileIdProperty), profileId, StringComparison.Ordinal))
                {
                    continue;
                }

                var roleName = Read(activity.Properties, AIServiceIdentityWorkflows.RoleNameProperty);

                if (roleName is not null && await roles.IsUsableAsync(roleName) && !await roles.CanChooseAsync(person, roleName))
                {
                    locking.Add($"{workflowType.Name} ({roleName})");
                }
            }
        }

        return [.. locking];
    }

    /// <summary>
    /// Gets the refusal for a change of a profile that workflows run as a role the person may not choose.
    /// </summary>
    /// <param name="locking">The workflows, as "workflow (role)".</param>
    /// <returns>The message.</returns>
    public static string GetMessage(IEnumerable<string> locking)
        => $"Workflows run this profile as a role you may not choose: {string.Join(", ", locking)}. You can't change its tools, agents, connections, instructions or deployments until their AI tasks run as a visitor or as a role you may choose.";

    private static string Read(JsonObject properties, string name)
        => properties?[name] is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text)
            ? text.Trim()
            : null;
}
