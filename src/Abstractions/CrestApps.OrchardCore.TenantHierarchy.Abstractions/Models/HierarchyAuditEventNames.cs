namespace CrestApps.OrchardCore.TenantHierarchy.Models;

/// <summary>
/// Contains the names of the events the parent tenant records in its hierarchy activity log.
/// </summary>
public static class HierarchyAuditEventNames
{
    /// <summary>
    /// The audit trail category of the tenant hierarchy events.
    /// </summary>
    public const string Category = "TenantHierarchy";

    /// <summary>
    /// A child tenant was created.
    /// </summary>
    public const string Created = "Created";

    /// <summary>
    /// A child tenant finished its setup.
    /// </summary>
    public const string SetupSucceeded = "SetupSucceeded";

    /// <summary>
    /// The setup of a child tenant failed.
    /// </summary>
    public const string SetupFailed = "SetupFailed";

    /// <summary>
    /// A child tenant was edited.
    /// </summary>
    public const string Edited = "Edited";

    /// <summary>
    /// A child tenant was suspended.
    /// </summary>
    public const string Suspended = "Suspended";

    /// <summary>
    /// The plan of a child tenant was changed.
    /// </summary>
    public const string PlanChanged = "PlanChanged";

    /// <summary>
    /// The first local administrator of a child tenant was invited.
    /// </summary>
    public const string AdministratorInvited = "AdministratorInvited";

    /// <summary>
    /// The first local administrator of a child tenant set a password.
    /// </summary>
    public const string AdministratorAccepted = "AdministratorAccepted";

    /// <summary>
    /// A person decided to keep a child tenant suspended that an automation suspended.
    /// </summary>
    public const string SuspensionHeld = "SuspensionHeld";

    /// <summary>
    /// A child tenant was resumed.
    /// </summary>
    public const string Resumed = "Resumed";

    /// <summary>
    /// A child tenant was reloaded.
    /// </summary>
    public const string Reloaded = "Reloaded";

    /// <summary>
    /// A child tenant was scheduled for removal.
    /// </summary>
    public const string RemovalScheduled = "RemovalScheduled";

    /// <summary>
    /// A child tenant that was scheduled for removal was restored.
    /// </summary>
    public const string Restored = "Restored";

    /// <summary>
    /// Somebody asked for a child tenant to be brought back to what it was at an earlier moment.
    /// </summary>
    public const string RestoreRequested = "RestoreRequested";

    /// <summary>
    /// Somebody let a child tenant that was brought back work by itself again.
    /// </summary>
    public const string WorkReleased = "WorkReleased";

    /// <summary>
    /// The copy of a child tenant from before it was brought back was removed.
    /// </summary>
    public const string KeptCopyRemoved = "KeptCopyRemoved";

    /// <summary>
    /// A child tenant was removed.
    /// </summary>
    public const string Removed = "Removed";

    /// <summary>
    /// The removal of a child tenant failed.
    /// </summary>
    public const string RemovalFailed = "RemovalFailed";

    /// <summary>
    /// A feature was enabled in a child tenant.
    /// </summary>
    public const string FeatureEnabled = "FeatureEnabled";

    /// <summary>
    /// A feature was disabled in a child tenant.
    /// </summary>
    public const string FeatureDisabled = "FeatureDisabled";

    /// <summary>
    /// An access grant was added.
    /// </summary>
    public const string GrantAdded = "GrantAdded";

    /// <summary>
    /// An access grant was removed.
    /// </summary>
    public const string GrantRemoved = "GrantRemoved";

    /// <summary>
    /// A parent user entered a child tenant.
    /// </summary>
    public const string Entered = "Entered";

    /// <summary>
    /// A request to enter a child tenant was refused.
    /// </summary>
    public const string EntryRefused = "EntryRefused";

    /// <summary>
    /// A delegated access session ended.
    /// </summary>
    public const string SessionEnded = "SessionEnded";

    /// <summary>
    /// A registry entry that the platform changed was dismissed.
    /// </summary>
    public const string Dismissed = "Dismissed";
}
