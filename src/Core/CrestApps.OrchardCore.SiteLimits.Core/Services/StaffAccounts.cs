using Microsoft.AspNetCore.Identity;
using OrchardCore;
using OrchardCore.Admin;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Security.Services;
using OrchardCore.Users.Indexes;
using OrchardCore.Users.Models;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.SiteLimits.Core.Services;

/// <summary>
/// Knows which accounts can open the admin: those that are enabled and have a role that may.
/// </summary>
public sealed class StaffAccounts
{
    private readonly IRoleService _roleService;
    private readonly ILookupNormalizer _normalizer;
    private readonly ISession _session;

    /// <summary>
    /// Initializes a new instance of the <see cref="StaffAccounts"/> class.
    /// </summary>
    /// <param name="roleService">The roles.</param>
    /// <param name="normalizer">Writes role names as the index holds them.</param>
    /// <param name="session">The YesSql session.</param>
    public StaffAccounts(IRoleService roleService, ILookupNormalizer normalizer, ISession session)
    {
        _roleService = roleService;
        _normalizer = normalizer;
        _session = session;
    }

    /// <summary>
    /// Returns the normalized names of the roles that open the admin. What every account or visitor may do makes nobody staff.
    /// </summary>
    public async Task<string[]> GetRolesAsync()
        => [.. (await _roleService.GetRolesAsync())
            .OfType<Role>()
            .Where(role => !IsForEveryone(role.RoleName) && OpensAdmin(role))
            .Select(role => _normalizer.NormalizeName(role.RoleName))];

    /// <summary>
    /// Counts the staff accounts.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<int> CountAsync(CancellationToken cancellationToken = default)
        => (await FindIdsAsync(await GetRolesAsync(), userId: null, cancellationToken)).Count;

    /// <summary>
    /// Whether a user has a role that opens the admin, as the user is now in memory.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="roles">The roles that open the admin.</param>
    public bool IsStaff(User user, string[] roles)
        => user.IsEnabled && user.RoleNames.Any(role => roles.Contains(_normalizer.NormalizeName(role), StringComparer.OrdinalIgnoreCase));

    /// <summary>
    /// Whether a user is stored as a staff account.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="roles">The roles that open the admin.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<bool> IsStoredAsStaffAsync(User user, string[] roles, CancellationToken cancellationToken = default)
        => !string.IsNullOrEmpty(user.UserId) && (await FindIdsAsync(roles, user.UserId, cancellationToken)).Count > 0;

    // The account of somebody with two such roles is one account.
    private async Task<HashSet<string>> FindIdsAsync(string[] roles, string userId, CancellationToken cancellationToken)
    {
        if (roles.Length == 0)
        {
            return [];
        }

        var query = _session.Query<User>()
            .With<UserByRoleNameIndex>(index => index.RoleName.IsIn(roles))
            .With<UserIndex>(index => index.IsEnabled);

        if (userId is not null)
        {
            query = query.Where(index => index.UserId == userId);
        }

        return [.. (await query.ListAsync(cancellationToken)).Select(user => user.UserId)];
    }

    private static bool OpensAdmin(Role role)
        => string.Equals(role.RoleName, OrchardCoreConstants.Roles.Administrator, StringComparison.OrdinalIgnoreCase) ||
            role.RoleClaims.Exists(claim => claim.ClaimType == Permission.ClaimType && claim.ClaimValue == AdminPermissions.AccessAdminPanel.Name);

    private static bool IsForEveryone(string role)
        => string.Equals(role, OrchardCoreConstants.Roles.Authenticated, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(role, OrchardCoreConstants.Roles.Anonymous, StringComparison.OrdinalIgnoreCase);
}
