using CrestApps.OrchardCore.AI.Agent.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Deployment;
using OrchardCore.Security.Permissions;
using OrchardCore.Workflows;

namespace CrestApps.OrchardCore.AI.Agent.Workflows.Access;

/// <summary>
/// Checks what saving a workflow from a recipe needs: the permission to import and the one to manage workflows.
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
}
