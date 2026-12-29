using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tickets;

/// <summary>
/// The permissions of changes. Who approves a change is decided by its approval policy (its CAB); these say who moves
/// changes and who keeps their templates and settings.
/// </summary>
public static class TicketsChangesPermissions
{
    /// <summary>
    /// Allows submitting, scheduling, implementing, reviewing and closing changes, and keeping standard change templates.
    /// </summary>
    public static readonly Permission ManageChanges = new("ManageChanges", LocalizationSource.Create("Manage changes", typeof(TicketsChangesPermissions)));

    /// <summary>
    /// Allows approving changes, for policies that name approvers by this permission, and making a standard change template
    /// of a plan someone else wrote.
    /// </summary>
    public static readonly Permission ApproveChanges = new("ApproveChanges", LocalizationSource.Create("Approve changes", typeof(TicketsChangesPermissions)));

    /// <summary>
    /// Allows seeing the change list and the change calendar; each change also needs its ticket's view permission.
    /// </summary>
    public static readonly Permission ViewChanges = new("ViewChanges", LocalizationSource.Create("View changes", typeof(TicketsChangesPermissions)), [ManageChanges, ApproveChanges]);
}
