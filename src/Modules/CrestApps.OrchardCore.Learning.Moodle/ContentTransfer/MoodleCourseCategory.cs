using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Moves;
using OrchardCore.ContentManagement;
using OrchardCore.Entities;

namespace CrestApps.OrchardCore.Learning.Moodle.ContentTransfer;

/// <summary>
/// Puts an imported course in its category.
/// </summary>
internal static class MoodleCourseCategory
{
    /// <summary>
    /// Puts a course in its category. A move of a whole site says which one; a backup uploaded by hand goes in the one of
    /// the same name.
    /// </summary>
    /// <param name="categories">The course categories.</param>
    /// <param name="entry">The import.</param>
    /// <param name="course">The course here.</param>
    /// <param name="moodle">The course in Moodle.</param>
    public static async Task ApplyAsync(CourseCategoryService categories, ContentTransferEntry entry, ContentItem course, MoodleCourse moodle)
    {
        var categoryId = entry is not null && entry.TryGet<MoodleImportCategory>(out var chosen)
            ? chosen.CategoryId
            : string.IsNullOrWhiteSpace(moodle.CategoryName) ? null : await categories.FindOrAddAsync([moodle.CategoryName]);

        if (categoryId is not null)
        {
            await categories.SetCategoriesAsync(course, [categoryId]);
        }
    }
}
