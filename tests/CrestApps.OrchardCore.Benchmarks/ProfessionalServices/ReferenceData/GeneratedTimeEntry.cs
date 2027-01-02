namespace CrestApps.OrchardCore.Benchmarks.ProfessionalServices.ReferenceData;

/// <summary>
/// A generated time entry on a ticket or a project task. A benchmark maps it onto the Time Tracker's entry. Whether it
/// is billable comes from its stage (decision D-11), never from a flag on the entry.
/// </summary>
public sealed record GeneratedTimeEntry
{
    /// <summary>
    /// Gets the zero-based position of the record within its kind.
    /// </summary>
    public int Index { get; init; }

    /// <summary>
    /// Gets the stable identifier, such as <c>te-00000001</c>.
    /// </summary>
    public string Id { get; init; }

    /// <summary>
    /// Gets the identifier of the staff member who did the work.
    /// </summary>
    public string StaffId { get; init; }

    /// <summary>
    /// Gets the identifier of the account the work was for: the ticket's or the project's account.
    /// </summary>
    public string AccountId { get; init; }

    /// <summary>
    /// Gets the kind of record the time was logged against, one of <see cref="ProfessionalServicesReferenceVocabulary.SubjectKinds"/>.
    /// </summary>
    public string SubjectKind { get; init; }

    /// <summary>
    /// Gets the identifier of the ticket or project task.
    /// </summary>
    public string SubjectId { get; init; }

    /// <summary>
    /// Gets the Time Tracker stage, one of <see cref="ProfessionalServicesReferenceVocabulary.Stages"/>.
    /// </summary>
    public string StageId { get; init; }

    /// <summary>
    /// Gets the approval status, one of <see cref="ProfessionalServicesReferenceVocabulary.TimeEntryStatuses"/>: entries older than two
    /// weeks are approved, entries of the week before are submitted, and the last week's are drafts.
    /// </summary>
    public string Status { get; init; }

    /// <summary>
    /// Gets when the work started, in UTC.
    /// </summary>
    public DateTime StartUtc { get; init; }

    /// <summary>
    /// Gets the duration in minutes, a multiple of 15.
    /// </summary>
    public int Minutes { get; init; }
}
