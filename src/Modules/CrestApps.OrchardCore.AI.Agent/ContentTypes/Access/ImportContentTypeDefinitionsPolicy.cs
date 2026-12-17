using CrestApps.OrchardCore.AI.Agent.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Deployment;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.ContentTypes.Access;

/// <summary>
/// Checks what saving content type definitions from a recipe needs: the permission to import and the one to edit
/// content types.
/// </summary>
internal sealed class ImportContentTypeDefinitionsPolicy : AllPermissionsPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ImportContentTypeDefinitionsPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public ImportContentTypeDefinitionsPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => DeploymentPermissions.Import;

    /// <inheritdoc/>
    protected override IEnumerable<Permission> OtherPermissions => [OrchardCorePermissions.EditContentTypes];
}
