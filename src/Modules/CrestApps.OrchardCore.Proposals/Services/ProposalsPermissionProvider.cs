using OrchardCore;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// Lists the permissions of the module.
/// </summary>
public sealed class ProposalsPermissionProvider : IPermissionProvider
{
    private static readonly Permission[] _permissions = [ProposalsPermissions.ManageProposalSettings];

    /// <inheritdoc/>
    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult<IEnumerable<Permission>>(_permissions);

    /// <inheritdoc/>
    public IEnumerable<PermissionStereotype> GetDefaultStereotypes()
        =>
        [
            new PermissionStereotype { Name = OrchardCoreConstants.Roles.Administrator, Permissions = _permissions },
        ];
}
