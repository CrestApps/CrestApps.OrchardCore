namespace CrestApps.OrchardCore.Benchmarks.ProfessionalServices.ReferenceData;

/// <summary>
/// A generated project task. A benchmark maps it onto the Projects module's task record. Predecessors are always earlier
/// tasks of the same project, linked finish-to-start, so every project's task network is acyclic.
/// </summary>
public sealed record GeneratedProjectTask
{
    /// <summary>
    /// Gets the zero-based position of the record within its kind.
    /// </summary>
    public int Index { get; init; }

    /// <summary>
    /// Gets the stable identifier, such as <c>task-0000001</c>.
    /// </summary>
    public string Id { get; init; }

    /// <summary>
    /// Gets the identifier of the project the task belongs to.
    /// </summary>
    public string ProjectId { get; init; }

    /// <summary>
    /// Gets the zero-based position of the task within its project.
    /// </summary>
    public int Sequence { get; init; }

    /// <summary>
    /// Gets the task name.
    /// </summary>
    public string Name { get; init; }

    /// <summary>
    /// Gets the identifier of the assigned staff member.
    /// </summary>
    public string AssigneeStaffId { get; init; }

    /// <summary>
    /// Gets the planned duration in working minutes, a multiple of 60.
    /// </summary>
    public int DurationMinutes { get; init; }

    /// <summary>
    /// Gets the identifiers of the tasks this task follows (finish-to-start); empty when it has none.
    /// </summary>
    public IReadOnlyList<string> PredecessorTaskIds { get; init; }
}
