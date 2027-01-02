using OrchardCore;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.OutboundRules;

/// <summary>
/// Provides the permissions of Outbound Rules.
/// </summary>
internal sealed class OutboundRulesPermissionsProvider : IPermissionProvider
{
    private readonly IEnumerable<Permission> _allPermissions =
    [
        OutboundRulesPermissions.ManageOutboundRules,
        OutboundRulesPermissions.ViewOutboundDecisions,
        OutboundRulesPermissions.OverrideOutboundRules,
    ];

    /// <inheritdoc/>
    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult(_allPermissions);

    /// <inheritdoc/>
    public IEnumerable<PermissionStereotype> GetDefaultStereotypes()
        =>
        [
            new PermissionStereotype
            {
                Name = OrchardCoreConstants.Roles.Administrator,
                Permissions = _allPermissions,
            },
        ];
}
