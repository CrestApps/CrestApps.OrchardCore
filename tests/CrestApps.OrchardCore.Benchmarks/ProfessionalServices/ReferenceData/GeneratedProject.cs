namespace CrestApps.OrchardCore.Benchmarks.ProfessionalServices.ReferenceData;

/// <summary>
/// A generated project. A benchmark maps it onto the Projects module's project record. Its tasks are the contiguous
/// range of task indexes from <see cref="FirstTaskIndex"/>.
/// </summary>
public sealed record GeneratedProject
{
    /// <summary>
    /// Gets the zero-based position of the record within its kind.
    /// </summary>
    public int Index { get; init; }

    /// <summary>
    /// Gets the stable identifier, such as <c>prj-0001</c>.
    /// </summary>
    public string Id { get; init; }

    /// <summary>
    /// Gets the project name.
    /// </summary>
    public string Name { get; init; }

    /// <summary>
    /// Gets the identifier of the account the project is for.
    /// </summary>
    public string AccountId { get; init; }

    /// <summary>
    /// Gets the identifier of the staff member who manages the project.
    /// </summary>
    public string ManagerStaffId { get; init; }

    /// <summary>
    /// Gets the status, one of <see cref="ProfessionalServicesReferenceVocabulary.ProjectStatuses"/>.
    /// </summary>
    public string Status { get; init; }

    /// <summary>
    /// Gets the start date, a pure date.
    /// </summary>
    public DateOnly StartDate { get; init; }

    /// <summary>
    /// Gets the index of the project's first task.
    /// </summary>
    public int FirstTaskIndex { get; init; }

    /// <summary>
    /// Gets the number of tasks of the project.
    /// </summary>
    public int TaskCount { get; init; }
}
