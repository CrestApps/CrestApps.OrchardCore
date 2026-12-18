using CrestApps.OrchardCore.AI.Agent.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Deployment;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Deployment.Access;

/// <summary>
/// Checks what the list of deployment plans asks for: the permission to manage deployment plans and the one to export.
/// </summary>
internal sealed class ListDeploymentPlansPolicy : AllPermissionsPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ListDeploymentPlansPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public ListDeploymentPlansPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => DeploymentPermissions.ManageDeploymentPlan;

    /// <inheritdoc/>
    protected override IEnumerable<Permission> OtherPermissions => [DeploymentPermissions.Export];
}
