namespace CrestApps.OrchardCore.TimeTracker.Models;

/// <summary>
/// A correction of an approved entry: what it becomes and why.
/// </summary>
public sealed class TimeEntryReversal
{
    /// <summary>
    /// Gets or sets the entry.
    /// </summary>
    public string EntryId { get; set; }

    /// <summary>
    /// Gets or sets the stage it becomes.
    /// </summary>
    public string StageId { get; set; }

    /// <summary>
    /// Gets or sets the start it becomes, in UTC.
    /// </summary>
    public DateTime StartUtc { get; set; }

    /// <summary>
    /// Gets or sets the end it becomes, in UTC.
    /// </summary>
    public DateTime? EndUtc { get; set; }

    /// <summary>
    /// Gets or sets the note it becomes.
    /// </summary>
    public string Note { get; set; }

    /// <summary>
    /// Gets or sets the work role it becomes.
    /// </summary>
    public string WorkRoleId { get; set; }

    /// <summary>
    /// Gets or sets why; required.
    /// </summary>
    public string Reason { get; set; }
}
