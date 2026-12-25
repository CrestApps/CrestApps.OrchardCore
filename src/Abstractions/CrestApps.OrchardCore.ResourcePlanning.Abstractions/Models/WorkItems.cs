using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.ResourcePlanning.Models;

/// <summary>
/// Where a work item stands, in the few states resource planning reads from every source.
/// </summary>
public enum WorkItemStatus
{
    /// <summary>Planned and not started.</summary>
    Planned,

    /// <summary>Being worked on.</summary>
    InProgress,

    /// <summary>Done: it no longer needs anyone's time.</summary>
    Done,

    /// <summary>Not going ahead: its allocations are released.</summary>
    Cancelled,
}

/// <summary>
/// A person whose work a query asks for: a staff member and, when they have one, their user account. Sources that
/// assign work to users (tasks, tickets) match the user; sources that assign it to staff members (visits) match the
/// staff member.
/// </summary>
/// <param name="StaffMemberId">The staff member.</param>
/// <param name="UserId">Their user, or <see langword="null"/> for a person without an account.</param>
public sealed record WorkItemPerson(string StaffMemberId, string UserId);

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

/// <summary>
/// A piece of scheduled work as resource planning reads it from its source: what it is, who does it, when and how much
/// effort is left. A summary the viewer may not see has no title, number, address, account or parent: resource planning
/// shows it as busy time only.
/// </summary>
public sealed class WorkItemSummary
{
    /// <summary>
    /// Gets or sets the record, such as <c>ProjectTask:4x…</c>.
    /// </summary>
    public RecordRef Item { get; set; }

    /// <summary>
    /// Gets or sets the number people quote, such as T-00042, or <see langword="null"/> when masked.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets the title, or <see langword="null"/> when masked.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the address of the record's page (<c>~/…</c>), or <see langword="null"/> when masked.
    /// </summary>
    public string Url { get; set; }

    /// <summary>
    /// Gets or sets the account the work is for, or <see langword="null"/>.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets the record the work belongs to (such as its project), or an empty reference.
    /// </summary>
    public RecordRef Parent { get; set; }

    /// <summary>
    /// Gets or sets the name of <see cref="Parent"/>, or <see langword="null"/> when masked.
    /// </summary>
    public string ParentTitle { get; set; }

    /// <summary>
    /// Gets or sets the people the work is assigned to. A source that knows only a person's user leaves the staff member
    /// empty and the directory fills it in.
    /// </summary>
    public IReadOnlyList<WorkItemPerson> Assignees { get; set; } = [];

    /// <summary>
    /// Gets or sets the work role the work needs, or <see langword="null"/>.
    /// </summary>
    public string WorkRoleId { get; set; }

    /// <summary>
    /// Gets or sets when the work is planned to start, in UTC.
    /// </summary>
    public DateTime StartUtc { get; set; }

    /// <summary>
    /// Gets or sets when the work is planned to end, in UTC.
    /// </summary>
    public DateTime EndUtc { get; set; }

    /// <summary>
    /// Gets or sets the effort still to plan, in minutes, spread over the working days between start and end.
    /// </summary>
    public int EffortMinutes { get; set; }

    /// <summary>
    /// Gets or sets where the work stands.
    /// </summary>
    public WorkItemStatus Status { get; set; }

    /// <summary>
    /// Gets or sets whether the viewer may see the work. When not, the work is shown as busy time.
    /// </summary>
    public bool CanView { get; set; }

    /// <summary>
    /// Gets whether the work is a role demand: nobody is assigned and it needs a work role.
    /// </summary>
    public bool IsRoleDemand => Assignees.Count == 0 && !string.IsNullOrEmpty(WorkRoleId);

    /// <summary>
    /// Gets the staff members the work is assigned to.
    /// </summary>
    public IEnumerable<string> StaffMemberIds
        => Assignees.Select(person => person.StaffMemberId).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal);

    /// <summary>
    /// Removes what a viewer who may not see the work must not read, keeping the time it takes.
    /// </summary>
    /// <returns>The summary.</returns>
    public WorkItemSummary Mask()
    {
        CanView = false;
        Number = null;
        Title = null;
        Url = null;
        AccountId = null;
        Parent = default;
        ParentTitle = null;

        return this;
    }
}

/// <summary>
/// What became of giving a work item to a person.
/// </summary>
public sealed class WorkItemAssignResult
{
    /// <summary>
    /// Gets a result for a source that can't assign its work.
    /// </summary>
    public static WorkItemAssignResult NotSupported { get; } = new() { Errors = ["not-supported"] };

    /// <summary>
    /// Gets or sets why it was refused; empty when the work was assigned.
    /// </summary>
    public IReadOnlyList<string> Errors { get; set; } = [];

    /// <summary>
    /// Gets whether the work was assigned.
    /// </summary>
    public bool Succeeded => Errors.Count == 0;
}
