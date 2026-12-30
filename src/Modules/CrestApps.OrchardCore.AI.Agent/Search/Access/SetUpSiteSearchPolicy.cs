using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Indexing.Core;
using OrchardCore.Roles;
using OrchardCore.Search;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Search.Access;

/// <summary>
/// Checks what setting up the search of the site needs: the permissions of every admin page it stands in for, which are
/// the indexes, the search settings, the content types and the roles.
/// </summary>
internal sealed class SetUpSiteSearchPolicy : AllPermissionsPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SetUpSiteSearchPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public SetUpSiteSearchPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => IndexingPermissions.ManageIndexes;

    /// <inheritdoc/>
    protected override IEnumerable<Permission> OtherPermissions =>
    [
        SearchPermissions.ManageSearchSettings,
        OrchardCorePermissions.EditContentTypes,
        RolesPermissions.ManageRoles,
    ];
}
