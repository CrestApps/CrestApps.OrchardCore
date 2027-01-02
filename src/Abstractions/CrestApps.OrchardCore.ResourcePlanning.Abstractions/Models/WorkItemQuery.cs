using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.ResourcePlanning.Models;

/// <summary>
/// What a work item source is asked for: the scheduled work of some people in a period, and optionally the role demands
/// (work nobody is assigned to yet, that needs a work role).
/// </summary>
public sealed class WorkItemQuery
{
    /// <summary>
    /// Gets or sets the start of the period, in UTC. Items that end after it are included.
    /// </summary>
    public DateTime FromUtc { get; set; }

    /// <summary>
    /// Gets or sets the end of the period, in UTC. Items that start before it are included.
    /// </summary>
    public DateTime ToUtc { get; set; }

    /// <summary>
    /// Gets or sets the people whose assigned work is wanted; none returns no assigned work.
    /// </summary>
    public IReadOnlyList<WorkItemPerson> People { get; set; } = [];

    /// <summary>
    /// Gets or sets whether unassigned work that needs a work role (a role demand) is included.
    /// </summary>
    public bool IncludeRoleDemands { get; set; }

    /// <summary>
    /// Gets or sets the work roles role demands are narrowed to; empty means any.
    /// </summary>
    public IReadOnlyList<string> WorkRoleIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the account the work is narrowed to, or <see langword="null"/> for any.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets the record the work is narrowed to (such as a project), or an empty reference for any.
    /// </summary>
    public RecordRef Parent { get; set; }

    /// <summary>
    /// Gets or sets whether done and cancelled work is included.
    /// </summary>
    public bool IncludeClosed { get; set; }
}
