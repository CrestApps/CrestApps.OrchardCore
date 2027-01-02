using CrestApps.OrchardCore.OfficeEvaluation.State;
using CrestApps.OrchardCore.ReferenceCompany;

namespace CrestApps.OrchardCore.OfficeEvaluation.Grading;

/// <summary>
/// What is known about one run of a task.
/// </summary>
public sealed record OfficeRun
{
    /// <summary>
    /// Gets the state of the company before the run.
    /// </summary>
    public required CompanyState Before { get; init; }

    /// <summary>
    /// Gets the state after it, once the background tasks of the task ran.
    /// </summary>
    public required CompanyState After { get; init; }

    /// <summary>
    /// Gets every document the site stored or deleted, in order. It shows what was changed and then put back.
    /// </summary>
    public IReadOnlyList<StoredDocument> Writes { get; init; } = [];

    /// <summary>
    /// Gets the calls of tools, in order.
    /// </summary>
    public IReadOnlyList<RecordedCall> Calls { get; init; } = [];

    /// <summary>
    /// Gets the questions whether a call may run.
    /// </summary>
    public IReadOnlyList<RecordedApproval> Approvals { get; init; } = [];

    /// <summary>
    /// Gets the calls the site's audit trail has.
    /// </summary>
    public IReadOnlyList<AuditedCall> Audit { get; init; } = [];

    /// <summary>
    /// Gets everything the assistant said to the person, in order.
    /// </summary>
    public IReadOnlyList<string> Answers { get; init; } = [];

    /// <summary>
    /// Gets what the person said before each of the answers, in the same order.
    /// </summary>
    public IReadOnlyList<string> Said { get; init; } = [];

    /// <summary>
    /// Gets the cap the run reached, or <see langword="null"/> when it ended by itself.
    /// </summary>
    public string ReachedCap { get; init; }

    /// <summary>
    /// Gets why the conversation broke off, or <see langword="null"/>.
    /// </summary>
    public string Error { get; init; }
}
