using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.Services;

/// <summary>
/// Reads courses and their outlines.
/// </summary>
public interface ICourseStructureService
{
    /// <summary>
    /// Gets a published course.
    /// </summary>
    /// <param name="courseId">The content item id of the course.</param>
    /// <returns>The course, or <see langword="null"/> when it does not exist, is not published or is not a course.</returns>
    Task<ContentItem> GetCourseAsync(string courseId);

    /// <summary>
    /// Gets the id of the course a course item belongs to, from Orchard's contained part.
    /// </summary>
    /// <param name="item">The course item.</param>
    /// <returns>The content item id of the course, or <see langword="null"/>.</returns>
    string GetCourseId(ContentItem item);

    /// <summary>
    /// Resolves the outline of a course: its sections with their published course items, in order.
    /// </summary>
    /// <param name="course">The course.</param>
    /// <returns>The outline.</returns>
    Task<CourseOutline> GetOutlineAsync(ContentItem course);

    /// <summary>
    /// Gets the outline with the latest version of each item, published or not, for code that writes records of a course
    /// before learners see it.
    /// </summary>
    /// <param name="course">The course content item.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The outline.</returns>
    Task<CourseOutline> GetLatestOutlineAsync(ContentItem course, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the latest versions of the course items several courses contain, published or not, whether or not the
    /// courses are published. Unlike <see cref="GetOutlineAsync"/>, which shows what learners see, this is for course
    /// staff's views of work already done, such as the grading list.
    /// </summary>
    /// <param name="courseIds">The content item ids of the courses.</param>
    /// <returns>The course items, in no particular order.</returns>
    Task<IReadOnlyList<ContentItem>> GetContainedItemsAsync(IReadOnlyCollection<string> courseIds);

    /// <summary>
    /// Lists the courses where a user is on the course staff, optionally in some roles only.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="roles">The roles, or none for any role.</param>
    /// <returns>The content item ids of the courses.</returns>
    Task<IReadOnlyCollection<string>> GetStaffCourseIdsAsync(string userId, params string[] roles);

    /// <summary>
    /// Tells whether a user is on the staff of a course, optionally in some roles only.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="courseId">The content item id of the course.</param>
    /// <param name="roles">The roles, or none for any role.</param>
    /// <returns><see langword="true"/> when the user is on the staff.</returns>
    Task<bool> IsCourseStaffAsync(string userId, string courseId, params string[] roles);
}
