using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.TimeTracker.Models;

/// <summary>
/// What time entries to list.
/// </summary>
public sealed class TimeEntryQuery
{
    /// <summary>
    /// Gets or sets the people, or <see langword="null"/> for everyone.
    /// </summary>
    public IReadOnlyCollection<string> UserIds { get; set; }

    /// <summary>
    /// Gets or sets the stage, if one.
    /// </summary>
    public string StageId { get; set; }

    /// <summary>
    /// Gets or sets the start of the range, in UTC.
    /// </summary>
    public DateTime? FromUtc { get; set; }

    /// <summary>
    /// Gets or sets the end of the range, in UTC.
    /// </summary>
    public DateTime? ToUtc { get; set; }

    /// <summary>
    /// Gets or sets what in the source the entries stand for, such as a ticket, if one.
    /// </summary>
    public string SourceRef { get; set; }

    /// <summary>
    /// Gets or sets where the entries come from, one of <see cref="TimeTrackerConstants.Sources"/>, if one.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets several records the entries stand for, such as the tickets a report reads, or <see langword="null"/>
    /// for any.
    /// </summary>
    public IReadOnlyCollection<string> SourceRefs { get; set; }

    /// <summary>
    /// Gets or sets the record the entries count against (<see cref="TimeEntry.ChargedTo"/>), or <see langword="null"/>
    /// for any.
    /// </summary>
    public RecordRef? ChargedTo { get; set; }

    /// <summary>
    /// Gets or sets the work role of the entries, or <see langword="null"/> for any.
    /// </summary>
    public string WorkRoleId { get; set; }

    /// <summary>
    /// Gets or sets where the entries are in their period's approval, or <see langword="null"/> for any.
    /// </summary>
    public TimeEntryApprovalState? ApprovalState { get; set; }
}
