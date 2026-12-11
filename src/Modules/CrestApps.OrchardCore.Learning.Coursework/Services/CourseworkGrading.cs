using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Assessments;
using CrestApps.OrchardCore.Learning.Assessments.Core.Services;
using CrestApps.OrchardCore.Learning.Coursework.Core.Services;
using CrestApps.OrchardCore.Learning.Coursework.Models;
using CrestApps.OrchardCore.Learning.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.Coursework.Services;

/// <summary>
/// What a grader does with coursework, as the coursework grading pages and the coursework AI tools do it: who may list
/// and grade which work (<see cref="GradingScope"/>: graders of the learner's course, never their own work), what a
/// submission shows a grader (the rubric it is graded with, earlier attempts, the late penalty), and grading, returning
/// and opening a sign-off, where changing work that is already graded needs Override grades.
/// </summary>
public sealed class CourseworkGrading
{
    private readonly ISubmissionService _submissions;
    private readonly ICourseworkContentSource _contentSource;
    private readonly IContentManager _contentManager;
    private readonly ICourseStructureService _courseStructure;
    private readonly IEnrollmentStore _enrollments;
    private readonly GradingScope _scope;
    private readonly IAuthorizationService _authorizationService;

    /// <summary>
    /// Initializes a new instance of the <see cref="CourseworkGrading"/> class.
    /// </summary>
    public CourseworkGrading(
        ISubmissionService submissions,
        ICourseworkContentSource contentSource,
        IContentManager contentManager,
        ICourseStructureService courseStructure,
        IEnrollmentStore enrollments,
        GradingScope scope,
        IAuthorizationService authorizationService)
    {
        _submissions = submissions;
        _contentSource = contentSource;
        _contentManager = contentManager;
        _courseStructure = courseStructure;
        _enrollments = enrollments;
        _scope = scope;
        _authorizationService = authorizationService;
    }

    /// <summary>
    /// Finds a coursework item: its published version, or its latest one when it is not published.
    /// </summary>
    /// <param name="courseworkId">The coursework item's id.</param>
    /// <returns>The coursework, or <see langword="null"/> when it is not coursework.</returns>
    public async Task<ContentItem> FindCourseworkAsync(string courseworkId)
    {
        if (string.IsNullOrEmpty(courseworkId))
        {
            return null;
        }

        var coursework = await _contentSource.GetPublishedAsync(courseworkId) ?? await _contentManager.GetAsync(courseworkId, VersionOptions.Latest);

        return coursework is not null && coursework.Has<CourseworkPart>() ? coursework : null;
    }

    /// <summary>
    /// Whether a person may list the submissions of a coursework item: a grader of its course.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="coursework">The coursework item.</param>
    /// <returns><see langword="true"/> when they may.</returns>
    public async Task<bool> CanListAsync(ClaimsPrincipal user, ContentItem coursework)
    {
        var courses = await _scope.GetCourseIdsAsync(user);
        var courseId = coursework is null ? null : _courseStructure.GetCourseId(coursework);

        return courses is null || (courseId is not null && courses.Contains(courseId));
    }

    /// <summary>
    /// Finds a submission the person may grade.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="submissionId">The submission's id.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The submission, or <see langword="null"/> when it is not found or the person may not grade it.</returns>
    public async Task<Submission> FindGradableAsync(ClaimsPrincipal user, string submissionId, CancellationToken cancellationToken = default)
    {
        var submission = string.IsNullOrEmpty(submissionId) ? null : await _submissions.FindByIdAsync(submissionId, cancellationToken);

        return submission is not null && await _scope.CanGradeAsync(user, submission.UserId, submission.CourseId) ? submission : null;
    }

    /// <summary>
    /// Whether the person may change a grade already given.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <returns><see langword="true"/> when they hold Override grades.</returns>
    public Task<bool> CanOverrideAsync(ClaimsPrincipal user)
        => _authorizationService.AuthorizeAsync(user, AssessmentPermissions.OverrideGrades);

    /// <summary>
    /// Reads what a grader sees of a submission: its coursework, the rubric it is graded with (the one of its grade once
    /// graded), the earlier attempts, the late penalty, and whether the person may grade it now.
    /// </summary>
    /// <param name="user">The grader.</param>
    /// <param name="submission">The submission.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The details.</returns>
    public async Task<CourseworkSubmissionDetails> GetDetailsAsync(ClaimsPrincipal user, Submission submission, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(submission);

        var coursework = await _contentSource.GetPublishedAsync(submission.CourseworkId)
            ?? await _contentManager.GetAsync(submission.CourseworkId, VersionOptions.Latest);
        var part = coursework?.FindPart<CourseworkPart>() ?? new CourseworkPart();
        var rubricId = submission.Status == SubmissionStatus.Graded && !string.IsNullOrEmpty(submission.RubricId) ? submission.RubricId : part.RubricId;
        var rubric = string.IsNullOrEmpty(rubricId) ? null : (await _contentSource.GetPublishedAsync(rubricId))?.FindPart<RubricPart>();
        var earlier = (await _submissions.ListForEnrollmentAsync(submission.EnrollmentId, submission.CourseworkId, cancellationToken))
            .Where(candidate => candidate.ItemId != submission.ItemId)
            .ToList();
        var (daysLate, penalty) = CourseworkLatePolicy.Resolve(submission, part);

        return new CourseworkSubmissionDetails
        {
            Coursework = coursework,
            Part = part,
            Rubric = rubric,
            EarlierAttempts = earlier,

            // Grading or returning work that is already graded needs Override grades, as the posts check, so a grader
            // without it is not offered a form that ends in a refusal.
            CanGrade = submission.Current
                && submission.Status != SubmissionStatus.Returned
                && (submission.Status != SubmissionStatus.Graded || await CanOverrideAsync(user)),
            DaysLate = daysLate,
            LatePenaltyPercent = penalty,
        };
    }

    /// <summary>
    /// Grades a submission by rubric levels or points, with feedback. Work already graded is graded again only with
    /// Override grades and a reason.
    /// </summary>
    /// <param name="user">The grader.</param>
    /// <param name="submission">The submission, as <see cref="FindGradableAsync"/> found it.</param>
    /// <param name="choices">The level chosen for each rubric criterion.</param>
    /// <param name="points">The points, without a rubric.</param>
    /// <param name="feedback">The feedback.</param>
    /// <param name="reason">Why work already graded is graded again.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The result; <see cref="SubmissionErrors.OverrideRequired"/> when the grade needs Override grades.</returns>
    public async Task<SubmissionResult> GradeAsync(ClaimsPrincipal user, Submission submission, IDictionary<string, string> choices, decimal? points, string feedback, string reason, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(submission);

        // The read above is from before the lock; the service checks the permission again on its fresh read, so work
        // another grader graded meanwhile is not graded again without Override grades.
        var canOverride = await CanOverrideAsync(user);

        if (submission.Status == SubmissionStatus.Graded && !canOverride)
        {
            return SubmissionResult.Fail(SubmissionErrors.OverrideRequired, submission);
        }

        return await _submissions.GradeAsync(new GradeSubmissionRequest
        {
            SubmissionId = submission.ItemId,
            Actor = user.FindFirstValue(ClaimTypes.NameIdentifier),
            RubricChoices = choices ?? new Dictionary<string, string>(StringComparer.Ordinal),
            Points = points,
            Feedback = feedback,
            Reason = reason,
            CanOverrideGrades = canOverride,
        }, cancellationToken);
    }

    /// <summary>
    /// Returns a submission to the learner to hand in again, with feedback. Work already graded is returned only with
    /// Override grades.
    /// </summary>
    /// <param name="user">The grader.</param>
    /// <param name="submission">The submission, as <see cref="FindGradableAsync"/> found it.</param>
    /// <param name="feedback">The feedback.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The result.</returns>
    public async Task<SubmissionResult> ReturnAsync(ClaimsPrincipal user, Submission submission, string feedback, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(submission);

        var canOverride = await CanOverrideAsync(user);

        if (submission.Status == SubmissionStatus.Graded && !canOverride)
        {
            return SubmissionResult.Fail(SubmissionErrors.OverrideRequired, submission);
        }

        return await _submissions.ReturnAsync(submission.ItemId, feedback, user.FindFirstValue(ClaimTypes.NameIdentifier), canOverride, cancellationToken);
    }

    /// <summary>
    /// Opens a sign-off for a learner on coursework that takes no hand-in, ready to grade. Only a grader of the learner in
    /// the course may.
    /// </summary>
    /// <param name="user">The grader.</param>
    /// <param name="coursework">The coursework item.</param>
    /// <param name="enrollmentId">The learner's enrollment.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The result, or <see langword="null"/> when the person may not sign off this learner.</returns>
    public async Task<SubmissionResult> StartSignOffAsync(ClaimsPrincipal user, ContentItem coursework, string enrollmentId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(coursework);

        var enrollment = string.IsNullOrEmpty(enrollmentId) ? null : await _enrollments.FindByIdAsync(enrollmentId, cancellationToken);

        // The same rule as grading the learner's work: a grader of the learner in the course.
        if (enrollment is null || !await _scope.CanGradeAsync(user, enrollment.UserId, enrollment.CourseId))
        {
            return null;
        }

        return await _submissions.StartSignOffAsync(new SignOffRequest
        {
            CourseworkId = coursework.ContentItemId,
            EnrollmentId = enrollment.ItemId,
            Actor = user.FindFirstValue(ClaimTypes.NameIdentifier),
        }, cancellationToken);
    }
}

/// <summary>
/// What a grader sees of a submission besides the submission itself.
/// </summary>
public sealed class CourseworkSubmissionDetails
{
    /// <summary>
    /// Gets or sets the coursework item.
    /// </summary>
    public ContentItem Coursework { get; set; }

    /// <summary>
    /// Gets or sets the coursework's settings.
    /// </summary>
    public CourseworkPart Part { get; set; }

    /// <summary>
    /// Gets or sets the rubric the work is graded with, or <see langword="null"/>.
    /// </summary>
    public RubricPart Rubric { get; set; }

    /// <summary>
    /// Gets or sets the learner's other attempts.
    /// </summary>
    public IList<Submission> EarlierAttempts { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the person may grade or return the work now.
    /// </summary>
    public bool CanGrade { get; set; }

    /// <summary>
    /// Gets or sets how many days late the work was handed in.
    /// </summary>
    public int DaysLate { get; set; }

    /// <summary>
    /// Gets or sets the late penalty, as a percentage.
    /// </summary>
    public decimal LatePenaltyPercent { get; set; }
}
