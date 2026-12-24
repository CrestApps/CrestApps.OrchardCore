using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;
using OrchardCore.Workflows;

namespace CrestApps.OrchardCore.AI.Agent.Workflows.Access;

/// <summary>
/// Checks the permission to manage workflows, and the one to view secrets when an activity of the workflow names a secret,
/// as the designer does. An AI completion task may only get tools the caller may use.
/// </summary>
internal sealed class EditWorkflowDraftPolicy : AIToolPermissionPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EditWorkflowDraftPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public EditWorkflowDraftPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => WorkflowsPermissions.ManageWorkflows;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Refuse();
        }

        // The tool refuses operations it can't read, and saves nothing.
        AgentToolArguments.TryReadJsonArray(context.Arguments, "operations", out var operations);

        var decision = await WorkflowSecretReferences.AuthorizeAsync(AuthorizationService, context, operations);

        return decision.IsAllowed
            ? await WorkflowTaskTools.AuthorizeAsync(context, operations)
            : decision;
    }
}
