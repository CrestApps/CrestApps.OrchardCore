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
            var roleName = activity?.Properties?[RoleNameProperty] is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text)
                ? text.Trim()
                : null;

            if (roleName is not null && !await roles.CanChooseAsync(caller, roleName))
            {
                found.Add((activity, roleName));
            }
        }

        return found;
    }
}
