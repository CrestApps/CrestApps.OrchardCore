using CrestApps.OrchardCore.Learning.Coursework.Models;

namespace CrestApps.OrchardCore.Learning.Coursework.Services;

/// <summary>
/// A past submission to write with <see cref="ISubmissionImporter"/>.
/// </summary>
public sealed class SubmissionImport
{
    /// <summary>
    /// Gets or sets the submission. One with the id of a stored submission replaces it.
    /// </summary>
    public Submission Submission { get; set; }

    /// <summary>
    /// Gets or sets the files to keep with it, in place of those it has, or <see langword="null"/> to keep the files the
    /// submission names.
    /// </summary>
    public IReadOnlyList<SubmissionFileImport> Files { get; set; }

    /// <summary>
    /// Gets or sets the files that came with the feedback, in place of those it has, or <see langword="null"/> to keep
    /// the files the submission names.
    /// </summary>
    public IReadOnlyList<SubmissionFileImport> FeedbackFiles { get; set; }
}
