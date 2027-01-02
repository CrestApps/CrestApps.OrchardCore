using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Learning.Moodle.Services;

/// <summary>
/// Declares the permission to move a Moodle site here. No role gets it by itself.
/// </summary>
internal sealed class MoodlePermissionProvider : IPermissionProvider
{
    private static readonly IEnumerable<Permission> _allPermissions = [MoodlePermissions.MoveFromMoodle];

    /// <inheritdoc />
    public IEnumerable<PermissionStereotype> GetDefaultStereotypes()
        => [];

    /// <inheritdoc />
    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult(_allPermissions);
}
