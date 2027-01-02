namespace CrestApps.OrchardCore.ContactCenter.Jobs;

/// <summary>
/// The locks that jobs share because they change the same records. Every one of them is due each minute, so without it
/// they would start together and undo each other's changes.
/// </summary>
internal static class ContactCenterJobLocks
{
    /// <summary>
    /// The lock of the jobs that change offers, waiting callers and the state of agents.
    /// </summary>
    public const string Routing = "ContactCenter.Routing";

    /// <summary>
    /// The lock of the jobs that resume a paused recording.
    /// </summary>
    public const string Recording = "ContactCenter.Recording";

    /// <summary>
    /// How long a job that shares a lock can hold it.
    /// </summary>
    public static readonly TimeSpan Expiration = TimeSpan.FromMinutes(2);
}
