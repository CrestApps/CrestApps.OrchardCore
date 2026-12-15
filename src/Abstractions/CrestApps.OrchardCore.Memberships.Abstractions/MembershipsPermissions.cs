using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Memberships;

public static class MembershipsPermissions
{
    /// <summary>
    /// Sees members, changes the people a membership covers, and ends a membership early.
    /// </summary>
    public static readonly Permission ManageMemberships = new(
        "ManageMemberships",
        LocalizationSource.Create("Manage memberships", typeof(MembershipsPermissions)));

    /// <summary>
    /// Checks members in at the front desk with their card, which uses one of their visits.
    /// </summary>
    public static readonly Permission CheckInMembers = new(
        "CheckInMembers",
        LocalizationSource.Create("Check members in", typeof(MembershipsPermissions)),
        [ManageMemberships]);
}
