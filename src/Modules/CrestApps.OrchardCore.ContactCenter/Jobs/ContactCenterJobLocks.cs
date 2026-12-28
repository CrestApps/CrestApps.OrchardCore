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
    /// How long a job waits for the others. One that still has to wait after it leaves its work to its next run, a minute
    /// later.
    /// </summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(50);
}
