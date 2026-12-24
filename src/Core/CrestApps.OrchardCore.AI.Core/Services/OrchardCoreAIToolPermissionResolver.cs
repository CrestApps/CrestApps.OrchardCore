using CrestApps.Core.AI.Tooling;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// Turns the permission names an access rule of a tool configured as data names, and its record's default
/// permission, into Orchard Core permissions. A name that no enabled feature declares lets nobody in.
/// </summary>
public sealed class OrchardCoreAIToolPermissionResolver : IAIToolPermissionResolver
{
    private readonly IPermissionService _permissionService;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrchardCoreAIToolPermissionResolver"/> class.
    /// </summary>
    /// <param name="permissionService">The service that lists the permissions of the enabled features.</param>
    public OrchardCoreAIToolPermissionResolver(IPermissionService permissionService)
    {
        _permissionService = permissionService;
    }

    /// <inheritdoc/>
    public async ValueTask<AIToolPermissionCheck> ResolveAsync(string permissionName, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(permissionName))
        {
            return null;
        }

        var permission = await _permissionService.FindByNameAsync(permissionName.Trim());

        return permission is null
            ? null
            : new AIToolPermissionCheck(new PermissionRequirement(permission));
    }

    /// <inheritdoc/>
    public ValueTask<AIToolPermissionCheck> ResolveDefaultAsync(AIToolAccessResource resource, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(resource);

        // The record's own permission carries the "any" permission that implies it, so a role granted either passes.
        var permission = AIToolAccessPermissions.CreateDefaultPermission(resource);

        return ValueTask.FromResult(permission is null
            ? null
            : new AIToolPermissionCheck(new PermissionRequirement(permission)));
    }
}
