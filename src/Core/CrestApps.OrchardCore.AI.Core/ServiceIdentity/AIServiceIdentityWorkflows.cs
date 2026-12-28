using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Tooling;
using OrchardCore.Workflows.Models;

namespace CrestApps.OrchardCore.AI.Core.ServiceIdentity;

/// <summary>
/// Resolves who the AI tools of a workflow task run as: the role the task names, or a visitor. Never whoever triggered
/// the workflow: an event raised by an administrator must not hand the model the administrator's tools.
/// </summary>
public static class AIServiceIdentityWorkflows
{
    /// <summary>
    /// The property of a workflow AI task that holds the role its AI tools run as.
    /// </summary>
    public const string RoleNameProperty = "RunToolsAsRoleName";

    /// <summary>
    /// Gets the principal the AI tools of a workflow task run as. Pass it to
    /// <see cref="AIServiceIdentityExtensions.BeginAIServiceIdentityScope"/> in the task's own method.
    /// </summary>
    /// <param name="services">The services of the workflow.</param>
    /// <param name="workflowContext">The running workflow.</param>
    /// <param name="roleName">The role the task names, or <see langword="null"/> for a visitor.</param>
    /// <param name="profileId">The AI profile the task uses, if any.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The service principal, or <see langword="null"/> for a visitor.</returns>
    public static async ValueTask<ClaimsPrincipal> ResolveAsync(
        IServiceProvider services,
        WorkflowExecutionContext workflowContext,
        string roleName,
        string profileId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (string.IsNullOrWhiteSpace(roleName))
        {
            return null;
        }

        var context = new AIServiceIdentityContext(AIServiceIdentityKind.Workflow, services)
        {
            ProfileId = profileId,
            WorkflowId = workflowContext?.WorkflowType?.WorkflowTypeId,
            WorkflowInstanceId = workflowContext?.WorkflowId,
        };

        context.Properties[AIServiceIdentityPrincipals.RoleNameProperty] = roleName;

        return await services.ResolveAIServiceIdentityAsync(context, cancellationToken);
    }

    /// <summary>
    /// Gets the activities of a new workflow, or a new copy of one, whose AI tools run as a role the caller may not
    /// choose. The AI tools that write workflows refuse such a role, and the copy tool clears it.
    /// </summary>
    /// <param name="roles">The roles.</param>
    /// <param name="caller">The caller of the AI tool.</param>
    /// <param name="activities">The activities of the workflow.</param>
    /// <returns>Each such activity with its role.</returns>
    public static async Task<IReadOnlyList<(ActivityRecord Activity, string RoleName)>> FindUnchoosableRolesAsync(
        AIServiceIdentityRoles roles,
        ClaimsPrincipal caller,
        IEnumerable<ActivityRecord> activities)
    {
        ArgumentNullException.ThrowIfNull(roles);

        var found = new List<(ActivityRecord, string)>();

        foreach (var activity in activities ?? [])
        {
            foreach (var roleName in GetRoleNames(activity?.Properties))
            {
                if (!await roles.CanChooseAsync(caller, roleName))
                {
                    found.Add((activity, roleName));
                }
            }
        }

        return found;
    }

    /// <summary>
    /// Gets the roles a workflow task names. Orchard Core reads the properties of a task ignoring the case of their names,
    /// so <c>runToolsAsRoleName</c> names a role too, and a task may hold both.
    /// </summary>
    /// <param name="properties">The task's properties.</param>
    /// <returns>The roles; empty when the task runs its tools as a visitor.</returns>
    public static IReadOnlyList<string> GetRoleNames(JsonObject properties)
        => GetTexts(properties, RoleNameProperty);

    /// <summary>
    /// Takes the role from a workflow task, whatever the case of the property's name, so it runs its tools as a visitor.
    /// </summary>
    /// <param name="properties">The task's properties.</param>
    public static void RemoveRoleName(JsonObject properties)
        => Remove(properties, RoleNameProperty);

    /// <summary>
    /// Gets every value of a property, ignoring the case of its name as the reader of the task does.
    /// </summary>
    /// <param name="properties">The properties.</param>
    /// <param name="name">The name of the property.</param>
    /// <returns>The values.</returns>
    internal static IEnumerable<JsonNode> GetValues(JsonObject properties, string name)
        => (properties ?? []).Where(property => string.Equals(property.Key, name, StringComparison.OrdinalIgnoreCase)).Select(property => property.Value);

    /// <summary>
    /// Gets every text of a property, trimmed, ignoring the case of its name as the reader of the task does.
    /// </summary>
    /// <param name="properties">The properties.</param>
    /// <param name="name">The name of the property.</param>
    /// <returns>The texts that are not blank.</returns>
    internal static IReadOnlyList<string> GetTexts(JsonObject properties, string name)
        => [.. GetValues(properties, name)
            .Select(node => node is JsonValue value && value.TryGetValue<string>(out var text) ? text?.Trim() : null)
            .Where(text => !string.IsNullOrEmpty(text))
            .Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// Removes a property, ignoring the case of its name.
    /// </summary>
    /// <param name="properties">The properties.</param>
    /// <param name="name">The name of the property.</param>
    internal static void Remove(JsonObject properties, string name)
    {
        foreach (var key in (properties ?? []).Select(property => property.Key).Where(key => string.Equals(key, name, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            properties.Remove(key);
        }
    }
}
