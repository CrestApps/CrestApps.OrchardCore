using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.DataConnectors;

/// <summary>
/// Provides <see cref="IntegrationPermissions.ManageIntegrations"/>, the permission every integration connector shares,
/// once however many connectors are enabled. A connector registers it with
/// <see cref="IntegrationPermissionsServiceCollectionExtensions.AddIntegrationPermissions"/> and leaves it out of its own
/// provider: Orchard Core logs an error for a permission two providers return.
/// </summary>
public sealed class IntegrationPermissionsProvider : IPermissionProvider
{
    private static readonly IEnumerable<Permission> _permissions = [IntegrationPermissions.ManageIntegrations];

    /// <inheritdoc/>
    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult(_permissions);

    /// <inheritdoc/>
    public IEnumerable<PermissionStereotype> GetDefaultStereotypes()
        =>
        [
            new PermissionStereotype
            {
                Name = global::OrchardCore.OrchardCoreConstants.Roles.Administrator,
                Permissions = _permissions,
            },
        ];
}
