using CrestApps.OrchardCore.Learning.Coursework.Core.Services;
using CrestApps.OrchardCore.Learning.Coursework.Models;
using CrestApps.OrchardCore.Learning.Coursework.ViewModels;
using CrestApps.OrchardCore.Learning.Models;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Coursework.Services;

/// <summary>
/// What a learner sees of a coursework item, as the coursework panel of the player and the learner's coursework AI tools
/// show it: their own submissions (newest first), whether they may hand work in now, the due and close dates, and the
/// rubric their work is graded with. Another learner's submission is never included.
/// </summary>
public sealed class CourseworkLearnerPanel
{
    private readonly CourseworkLearnerResolver _learnerResolver;
    private readonly ISubmissionService _submissions;
    private readonly ICourseworkContentSource _contentSource;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="CourseworkLearnerPanel"/> class.
    /// </summary>
    public CourseworkLearnerPanel(
        CourseworkLearnerResolver learnerResolver,
        ISubmissionService submissions,
        ICourseworkContentSource contentSource,
        IClock clock)
    {
        _learnerResolver = learnerResolver;
        _submissions = submissions;
        _contentSource = contentSource;
        _clock = clock;
    }

    /// <summary>
    /// Fills the panel of a coursework item for a learner.
    /// </summary>
    /// <param name="model">The panel to fill.</param>
    /// <param name="userId">The learner's user id, or <see langword="null"/> for a visitor.</param>
    /// <param name="coursework">The coursework item.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The learner's enrollment in the coursework's course, or <see langword="null"/>.</returns>
    public async Task<Enrollment> FillAsync(CourseworkPanelViewModel model, string userId, ContentItem coursework, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(coursework);

        var part = coursework.FindPart<CourseworkPart>() ?? new CourseworkPart();
        var learner = await _learnerResolver.ResolveAsync(userId, coursework);
        var now = _clock.UtcNow;

        model.CourseworkId = coursework.ContentItemId;
        model.Part = part;
        model.SignedIn = !string.IsNullOrEmpty(userId);
        model.Enrolled = learner?.Enrollment is not null;
        model.EnrollmentActive = learner?.Enrollment?.Status == EnrollmentStatus.Active;
        model.PastDue = part.DueUtc is { } due && now > DateTime.SpecifyKind(due, DateTimeKind.Utc);
        model.CloseUtc = CourseworkLatePolicy.GetCloseUtc(part);
        model.Closed = CourseworkLatePolicy.IsClosed(part, now);

        if (learner?.Enrollment is not null)
        {
            model.Submissions = (await _submissions.ListForEnrollmentAsync(learner.Enrollment.ItemId, model.CourseworkId, cancellationToken))
                .Where(submission => string.Equals(submission.UserId, userId, StringComparison.Ordinal))
                .ToList();
        }

        var latest = model.Latest;

        // Past the close date only work a grader returned is taken again.
        model.CanSubmit = model.EnrollmentActive && part.SubmissionType != CourseworkSubmissionType.SignOff && (latest?.Status == SubmissionStatus.Returned
            || (!model.Closed && (latest is null || (latest.Status == SubmissionStatus.Submitted && part.AllowResubmission))));

        var rubricId = latest?.Status == SubmissionStatus.Graded && !string.IsNullOrEmpty(latest.RubricId) ? latest.RubricId : part.RubricId;

        model.Rubric = string.IsNullOrEmpty(rubricId) ? null : (await _contentSource.GetPublishedAsync(rubricId))?.FindPart<RubricPart>();

        return learner?.Enrollment;
    }
}
