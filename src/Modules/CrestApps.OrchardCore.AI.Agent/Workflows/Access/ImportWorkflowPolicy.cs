using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Deployment;
using OrchardCore.Security.Permissions;
using OrchardCore.Workflows;

namespace CrestApps.OrchardCore.AI.Agent.Workflows.Access;

/// <summary>
/// Checks what saving a workflow from a recipe needs: the permission to import, the one to manage workflows, and the one to
/// view secrets when the recipe names a secret. An AI completion task may only get tools the caller may use.
/// </summary>
internal sealed class ImportWorkflowPolicy : AllPermissionsPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ImportWorkflowPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public ImportWorkflowPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => DeploymentPermissions.Import;

    /// <inheritdoc/>
    protected override IEnumerable<Permission> OtherPermissions => [WorkflowsPermissions.ManageWorkflows];

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        var decision = await base.AuthorizeAsync(context, cancellationToken);

        if (!decision.IsAllowed || !ImportRecipeBaseTool.TryGetRecipe(context.Arguments, out var recipe))
        {
            return decision;
        }

        var definition = WorkflowSecretReferences.Parse(recipe);
        decision = await WorkflowSecretReferences.AuthorizeAsync(AuthorizationService, context, definition);

        return decision.IsAllowed
            ? await WorkflowTaskTools.AuthorizeAsync(context, definition)
            : decision;
    }
}
