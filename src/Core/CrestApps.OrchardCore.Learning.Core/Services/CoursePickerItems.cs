using System.Text.Json;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.Core.Services;

/// <summary>
/// Builds what a course picker (the item selector on the <c>LearningCourseSearch</c> route) starts with.
/// </summary>
public static class CoursePickerItems
{
    /// <summary>
    /// Gets the chosen courses as the picker's initial items. A course that no longer exists is left out.
    /// </summary>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="courseIds">The chosen courses.</param>
    /// <returns>The items as JSON, in the order of the ids.</returns>
    public static async Task<string> GetChosenJsonAsync(IContentManager contentManager, IEnumerable<string> courseIds)
    {
        ArgumentNullException.ThrowIfNull(contentManager);

        var ids = (courseIds ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToArray();

        if (ids.Length == 0)
        {
            return "[]";
        }

        var titles = (await contentManager.GetAsync(ids, VersionOptions.Latest))
            .ToDictionary(course => course.ContentItemId, course => course.DisplayText, StringComparer.Ordinal);

        return JsonSerializer.Serialize(ids
            .Where(titles.ContainsKey)
            .Select(id => new { value = id, text = titles[id] }));
    }
}
