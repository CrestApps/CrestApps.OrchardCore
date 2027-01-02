using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Users.AccessReview;

/// <summary>
/// A permission of a role.
/// </summary>
public sealed record AccessReviewRolePermissionRow(string RoleName, string RoleDescription, bool GrantsEveryPermission, string Permission, string PermissionDescription, string Category, bool SecurityCritical, bool Known);
