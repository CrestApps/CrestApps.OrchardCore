using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Users.Core;

/// <summary>
/// Represents the user permissions.
/// </summary>
public static class UserPermissions
{
    public readonly static Permission ManageDisplaySettings = new("ManageDisplaySettings", LocalizationSource.Create("Manage the user display name settings.", typeof(UserPermissions)));

    public readonly static Permission ManageUserAudiences = new("ManageUserAudiences", LocalizationSource.Create("Manage user audiences.", typeof(UserPermissions)));

    public readonly static Permission ManageCohorts = new("ManageCohorts", LocalizationSource.Create("Manage cohorts and their members.", typeof(UserPermissions)));

    public readonly static Permission ManageSessionPolicy = new("ManageSessionPolicy", LocalizationSource.Create("Manage the session and sign-in policy.", typeof(UserPermissions)), isSecurityCritical: true);

    public readonly static Permission ManageAvatarSettings =new("ManageAvatarSettings", LocalizationSource.Create("Manage the avatar settings.", typeof(UserPermissions)));

    /// <summary>
    /// Reads the access review: every user with their roles, sign-ins and memberships, and the permissions of each role.
    /// For auditors and security administrators; it changes nothing.
    /// </summary>
    public readonly static Permission ViewAccessReview = new("ViewAccessReview", LocalizationSource.Create("View the access review: users, roles, permissions, sign-ins and memberships.", typeof(UserPermissions)), isSecurityCritical: true);
}
