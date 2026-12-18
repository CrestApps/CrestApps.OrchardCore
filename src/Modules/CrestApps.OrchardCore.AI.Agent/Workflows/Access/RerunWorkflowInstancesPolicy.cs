using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;
using OrchardCore.Workflows;

namespace CrestApps.OrchardCore.AI.Agent.Workflows.Access;

/// <summary>
/// Checks the permission to manage workflows, and the one to execute them unless the call restarts the instances, as
/// the workflow instances page does.
/// </summary>
internal sealed class RerunWorkflowInstancesPolicy : AIToolPermissionPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RerunWorkflowInstancesPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public RerunWorkflowInstancesPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => WorkflowsPermissions.ManageWorkflows;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var restarts = string.Equals(context.Arguments.GetFirstValueOrDefault<string>("mode")?.Trim(), "restart", StringComparison.OrdinalIgnoreCase);

        return await AuthorizationService.AuthorizeAsync(context.User, Permission) &&
            (restarts || await AuthorizationService.AuthorizeAsync(context.User, WorkflowsPermissions.ExecuteWorkflows))
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse();
    }
}
