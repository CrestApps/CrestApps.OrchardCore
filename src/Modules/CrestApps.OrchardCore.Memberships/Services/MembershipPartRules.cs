using OrchardCore;
using OrchardCore.Security.Services;

namespace CrestApps.OrchardCore.Memberships.Services;

/// <summary>
/// The rules of a membership product's Membership part, shared by the part's editor (<c>MembershipPartDisplayDriver</c>)
/// and <c>setProductMembership</c>: the roles a member may be put in, and how long one unit lasts.
/// </summary>
internal static class MembershipPartRules
{
    /// <summary>
    /// The most days one unit of a membership lasts.
    /// </summary>
    public const int MaxDurationDays = 3650;

    /// <summary>
    /// The most people one membership covers, the buyer included.
    /// </summary>
    public const int MaxPeople = 20;

    /// <summary>
    /// The most visits a visit pack holds.
    /// </summary>
    public const int MaxVisits = 1000;

    /// <summary>
    /// The most days before the end that the buyer is reminded to renew.
    /// </summary>
    public const int MaxReminderDays = 365;

    // Everyone is in these already, and no purchase should make anyone an administrator.
    private static readonly string[] _excludedRoles = [OrchardCoreConstants.Roles.Anonymous, OrchardCoreConstants.Roles.Authenticated, OrchardCoreConstants.Roles.Administrator];

    /// <summary>
    /// Gets whether a role can never be given by a membership: Anonymous and Authenticated, which everyone is in, and
    /// Administrator, which no purchase may give.
    /// </summary>
    /// <param name="roleName">The role's name.</param>
    public static bool IsExcluded(string roleName)
        => _excludedRoles.Contains(roleName, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Lists the roles a membership may put its members in, in name order.
    /// </summary>
    /// <param name="roleService">The role service.</param>
    public static async Task<IReadOnlyList<string>> GetRolesAsync(IRoleService roleService)
        => [.. (await roleService.GetRoleNamesAsync()).Where(role => !IsExcluded(role)).Order(StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// Gets whether a length in days is allowed: from 0 (it doesn't end) to <see cref="MaxDurationDays"/>.
    /// </summary>
    /// <param name="days">The number of days.</param>
    public static bool IsDuration(int days)
        => days is >= 0 and <= MaxDurationDays;
}
