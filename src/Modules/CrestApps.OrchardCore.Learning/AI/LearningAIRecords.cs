using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.AI;

/// <summary>
/// Finds the course, the person and the enrollment a tool call names. The tools and the policies that decide who may call
/// them read a call the same way, so the access checked is for what the call does.
/// </summary>
internal sealed class LearningAIRecords
{
    private const int MaxSuggestions = 10;

    private readonly CourseLookup _courses;
    private readonly IEnrollmentStore _enrollments;

    /// <summary>
    /// Initializes a new instance of the <see cref="LearningAIRecords"/> class.
    /// </summary>
    /// <param name="courses">Finds courses.</param>
    /// <param name="enrollments">The enrollment store.</param>
    public LearningAIRecords(
        CourseLookup courses,
        IEnrollmentStore enrollments)
    {
        _courses = courses;
        _enrollments = enrollments;
    }

    /// <summary>
    /// Finds the course a text names.
    /// </summary>
    /// <param name="reference">The course's id or title.</param>
    /// <param name="visibleCourseIds">The courses the user may be told about, or <see langword="null"/> for every course.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The course, or a sentence that says why there isn't one.</returns>
    public async Task<(ContentItem Course, string Problem)> FindCourseAsync(string reference, IReadOnlyCollection<string> visibleCourseIds, CancellationToken cancellationToken)
    {
        var found = Visible(await _courses.FindCoursesAsync(reference, cancellationToken));

        if (found.Length == 1)
        {
            return (found[0], null);
        }

        if (found.Length > 1)
        {
            return (null, $"more than one course has the title '{reference}'. Give the id of one: {Names(found)}.");
        }

        var similar = Visible(await _courses.SearchCoursesAsync(reference, MaxSuggestions, cancellationToken));

        return (null, similar.Length == 0
            ? $"no course has the title or id '{reference}'."
            : $"no course has the title or id '{reference}'. Courses with these words in the title: {Names(similar)}.");

        ContentItem[] Visible(IReadOnlyList<ContentItem> courses)
            => [.. courses.Where(course => visibleCourseIds is null || visibleCourseIds.Contains(course.ContentItemId)).Take(MaxSuggestions)];

        static string Names(ContentItem[] courses)
            => string.Join(", ", courses.Select(course => $"{course.DisplayText} ({course.ContentItemId})"));
    }

    /// <summary>
    /// Finds the enrollment a text names.
    /// </summary>
    /// <param name="reference">The enrollment's id or number.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The enrollment, or <see langword="null"/>.</returns>
    public async Task<Enrollment> FindEnrollmentAsync(string reference, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reference))
        {
            return null;
        }

        if (await _enrollments.FindByIdAsync(reference, cancellationToken) is { } enrollment)
        {
            return enrollment;
        }

        var (_, numbered) = await _enrollments.PageAsync(new EnrollmentQuery { Number = reference }, 1, 1, cancellationToken);

        return numbered.Count > 0 ? numbered[0] : null;
    }
}
