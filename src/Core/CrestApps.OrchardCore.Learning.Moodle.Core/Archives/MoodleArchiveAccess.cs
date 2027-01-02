using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Archives;

/// <summary>
/// Says who may read the archive: people who may see the records of every learner, and the staff of a course for their
/// own courses.
/// </summary>
public sealed class MoodleArchiveAccess
{
    private readonly ICourseStructureService _courses;
    private readonly IAuthorizationService _authorizationService;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleArchiveAccess"/> class.
    /// </summary>
    /// <param name="courses">Knows the staff of courses.</param>
    /// <param name="authorizationService">The authorization service.</param>
    public MoodleArchiveAccess(
        ICourseStructureService courses,
        IAuthorizationService authorizationService)
    {
        _courses = courses;
        _authorizationService = authorizationService;
    }

    /// <summary>
    /// Gets the courses whose archive a person may read.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <returns>The courses, or <see langword="null"/> for every course.</returns>
    public async Task<IReadOnlyCollection<string>> GetCourseIdsAsync(ClaimsPrincipal user)
    {
        if (await _authorizationService.AuthorizeAsync(user, LearningPermissions.ViewLearnerRecords))
        {
            return null;
        }

        return await _authorizationService.AuthorizeAsync(user, LearningPermissions.ManageOwnCourses)
            ? await _courses.GetStaffCourseIdsAsync(user?.FindFirstValue(ClaimTypes.NameIdentifier))
            : [];
    }

    /// <summary>
    /// Gets whether a person may open the archive at all. Somebody who teaches no course yet finds it empty.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <returns><see langword="true"/> if they may.</returns>
    public async Task<bool> CanOpenAsync(ClaimsPrincipal user)
        => user is not null
            && (await _authorizationService.AuthorizeAsync(user, LearningPermissions.ViewLearnerRecords)
                || await _authorizationService.AuthorizeAsync(user, LearningPermissions.ManageOwnCourses));

    /// <summary>
    /// Gets whether a person may read the archive of a course.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="courseId">The course.</param>
    /// <returns><see langword="true"/> if they may.</returns>
    public async Task<bool> CanReadAsync(ClaimsPrincipal user, string courseId)
        => user is not null && await _authorizationService.AuthorizeAsync(user, LearningPermissions.ViewLearnerRecords, new LearningCourseResource(courseId));
}
