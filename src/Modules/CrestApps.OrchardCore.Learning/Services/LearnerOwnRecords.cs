using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Models;

namespace CrestApps.OrchardCore.Learning.Services;

/// <summary>
/// What a learner reads and changes of their own learning, for the learner pages and the learner's AI tools alike: the
/// transcript, the links a completed course offers (a certificate, a credential), and the learner's own enrollment for
/// an item they record progress on. Another person's enrollment is never returned.
/// </summary>
public sealed class LearnerOwnRecords
{
    private readonly IEnrollmentStore _enrollmentStore;
    private readonly ICourseStructureService _courseStructure;
    private readonly ICourseAccessService _courseAccess;
    private readonly IEnumerable<ICourseCompletionLinkProvider> _completionLinks;

    /// <summary>
    /// Initializes a new instance of the <see cref="LearnerOwnRecords"/> class.
    /// </summary>
    public LearnerOwnRecords(
        IEnrollmentStore enrollmentStore,
        ICourseStructureService courseStructure,
        ICourseAccessService courseAccess,
        IEnumerable<ICourseCompletionLinkProvider> completionLinks)
    {
        _enrollmentStore = enrollmentStore;
        _courseStructure = courseStructure;
        _courseAccess = courseAccess;
        _completionLinks = completionLinks;
    }

    /// <summary>
    /// Lists the learner's completed courses, most recent first.
    /// </summary>
    /// <param name="userId">The learner's user id.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The completed enrollments.</returns>
    public async Task<IReadOnlyList<Enrollment>> GetTranscriptAsync(string userId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(userId))
        {
            return [];
        }

        return (await _enrollmentStore.ListByUserAsync(userId, cancellationToken))
            .Where(enrollment => enrollment.Status == EnrollmentStatus.Completed && enrollment.Completion is not null)
            .OrderByDescending(enrollment => enrollment.CompletedUtc)
            .ToArray();
    }

    /// <summary>
    /// Gets the links a completed enrollment offers, such as its certificate, in their order.
    /// </summary>
    /// <param name="enrollment">The enrollment.</param>
    /// <returns>The links.</returns>
    public async Task<IReadOnlyList<CourseCompletionLink>> GetCompletionLinksAsync(Enrollment enrollment)
    {
        if (enrollment is not { Status: EnrollmentStatus.Completed })
        {
            return [];
        }

        var links = new List<CourseCompletionLink>();

        foreach (var provider in _completionLinks)
        {
            links.AddRange(await provider.GetLinksAsync(enrollment));
        }

        return links.Where(link => !string.IsNullOrEmpty(link?.Url) && !string.IsNullOrEmpty(link.Text)).OrderBy(link => link.Position).ToList();
    }

    /// <summary>
    /// Finds the learner's open enrollment in a course, or else their newest one.
    /// </summary>
    /// <param name="userId">The learner's user id.</param>
    /// <param name="courseId">The course.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The enrollment, or <see langword="null"/>.</returns>
    public async Task<Enrollment> FindOwnEnrollmentAsync(string userId, string courseId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(courseId))
        {
            return null;
        }

        var own = (await _enrollmentStore.ListByCourseForUserAsync(userId, courseId, cancellationToken))
            .Where(enrollment => enrollment.UserId == userId && enrollment.CourseId == courseId)
            .OrderByDescending(enrollment => enrollment.CreatedUtc)
            .ToArray();

        return own.FirstOrDefault(enrollment => enrollment.IsOpen) ?? own.FirstOrDefault();
    }

    /// <summary>
    /// Finds the enrollment a learner records progress on for an item: only their own, and only for an item of its
    /// course's outline that they may open now. Anything else is not found, as for an unknown enrollment.
    /// </summary>
    /// <param name="user">The learner.</param>
    /// <param name="enrollmentId">The enrollment.</param>
    /// <param name="itemId">The course item.</param>
    /// <returns>The enrollment, or <see langword="null"/>.</returns>
    public async Task<Enrollment> FindForProgressAsync(ClaimsPrincipal user, string enrollmentId, string itemId)
    {
        if (user?.Identity?.IsAuthenticated != true || string.IsNullOrEmpty(enrollmentId) || string.IsNullOrEmpty(itemId))
        {
            return null;
        }

        var enrollment = await _enrollmentStore.FindByIdAsync(enrollmentId);

        if (enrollment is null || enrollment.UserId != user.FindFirstValue(ClaimTypes.NameIdentifier))
        {
            return null;
        }

        var course = await _courseStructure.GetCourseAsync(enrollment.CourseId);
        var entry = course is null ? null : (await _courseStructure.GetOutlineAsync(course)).Find(itemId);

        if (entry is null || !(await _courseAccess.GetItemAccessAsync(user, entry.Item)).Allowed)
        {
            return null;
        }

        return enrollment;
    }
}
