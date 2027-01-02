using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Coursework.Models;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Coursework;

/// <summary>
/// What becomes of submitted work.
/// </summary>
/// <param name="Submission">The submission, without the place it belongs to.</param>
/// <param name="Work">The rows of the files handed in.</param>
/// <param name="Feedback">The rows of the files of the grader.</param>
/// <param name="Reason">What a person should know of it, or <see langword="null"/>.</param>
internal sealed record MoodleSubmissionContent(
    Submission Submission,
    IReadOnlyList<MoodleRecord> Work,
    IReadOnlyList<MoodleRecord> Feedback,
    ImportReason Reason);
