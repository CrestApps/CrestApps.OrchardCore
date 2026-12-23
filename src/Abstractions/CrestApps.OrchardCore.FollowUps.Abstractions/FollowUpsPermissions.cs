using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.FollowUps;

/// <summary>
/// The permissions of follow-ups.
/// </summary>
public static class FollowUpsPermissions
{
    /// <summary>
    /// Change the schedule, the send window and whether each kind of follow-up is on.
    /// </summary>
    public static readonly Permission ManageFollowUpSettings = new("ManageFollowUpSettings", LocalizationSource.Create("Manage follow-up settings", typeof(FollowUpsPermissions)), isSecurityCritical: true);

    /// <summary>
    /// Pause, resume and cancel follow-ups.
    /// </summary>
    public static readonly Permission ManageFollowUps = new("ManageFollowUps", LocalizationSource.Create("Manage follow-ups", typeof(FollowUpsPermissions)));

    /// <summary>
    /// See the list of follow-ups and the follow-ups of a record.
    /// </summary>
    public static readonly Permission ViewFollowUps = new("ViewFollowUps", LocalizationSource.Create("View follow-ups", typeof(FollowUpsPermissions)), [ManageFollowUps]);
}
