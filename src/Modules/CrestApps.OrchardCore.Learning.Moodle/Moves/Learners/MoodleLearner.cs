using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Learners;

/// <summary>
/// A person in a course, with their enrollment here. Two accounts of Moodle that are one person share it.
/// </summary>
internal sealed class MoodleLearner
{
    /// <summary>
    /// Gets the user.
    /// </summary>
    public string UserId { get; init; }

    /// <summary>
    /// Gets the course.
    /// </summary>
    public string CourseId { get; init; }

    /// <summary>
    /// Gets or sets the enrollment, or <see langword="null"/> when there is none yet.
    /// </summary>
    public Enrollment Enrollment { get; set; }

    /// <summary>
    /// Gets or sets the progress, or <see langword="null"/> when there is none yet.
    /// </summary>
    public EnrollmentProgress Progress { get; set; }

    /// <summary>
    /// Gets or sets the course with the latest version of its items.
    /// </summary>
    public CourseOutline Outline { get; set; }

    /// <summary>
    /// Gets or sets whether the enrollment was made on this site, not by a move.
    /// </summary>
    public bool IsOfThisSite { get; set; }

    /// <summary>
    /// Gets or sets whether the enrollment went on here since the move wrote it.
    /// </summary>
    public bool IsChangedHere { get; set; }

    /// <summary>
    /// Gets the accounts of Moodle whose records are in this batch, each with its course in Moodle.
    /// </summary>
    public HashSet<(string CourseId, string PersonId)> Accounts { get; } = [];

    /// <summary>
    /// Gets the progress on an item, which is added when there is none.
    /// </summary>
    /// <param name="contentItemId">The item.</param>
    /// <returns>The progress.</returns>
    public CourseItemProgress GetItem(string contentItemId)
    {
        if (Progress.Find(contentItemId) is { } item)
        {
            return item;
        }

        item = new CourseItemProgress { ContentItemId = contentItemId };
        Progress.Items.Add(item);

        return item;
    }
}
