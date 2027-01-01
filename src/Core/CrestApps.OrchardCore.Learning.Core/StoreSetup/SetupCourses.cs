using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Learning.Core.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.Core.StoreSetup;

/// <summary>
/// The courses the steps of Commerce's setup guide offer, and how they read the one chosen.
/// </summary>
public static class SetupCourses
{
    /// <summary>
    /// The most courses a step offers. A site with more has long been set up.
    /// </summary>
    public const int Maximum = 100;

    /// <summary>
    /// Makes the field a course is chosen in.
    /// </summary>
    /// <param name="name">The field's name.</param>
    /// <param name="label">The field's label.</param>
    /// <param name="courses">The courses to choose from, at least one.</param>
    /// <returns>The field.</returns>
    public static StoreSetupField Field(string name, LocalizedString label, IReadOnlyList<ContentItem> courses) => new()
    {
        Name = name,
        Label = label,
        Type = "select",
        Required = true,
        Value = courses[0].ContentItemId,
        Options = [.. courses.Select(course => new KeyValuePair<string, string>(course.ContentItemId, course.DisplayText))],
    };

    /// <summary>
    /// Gets the latest version of the course that was chosen.
    /// </summary>
    /// <param name="courses">The course lookup.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="courseId">The id entered.</param>
    /// <returns>The course, or <see langword="null"/> when the id names none.</returns>
    public static async Task<ContentItem> FindAsync(CourseLookup courses, IContentManager contentManager, string courseId)
    {
        var course = string.IsNullOrEmpty(courseId) ? null : await contentManager.GetAsync(courseId, VersionOptions.Latest);

        return course is not null && (await courses.ListCourseTypesAsync()).Contains(course.ContentType, StringComparer.Ordinal) ? course : null;
    }
}
