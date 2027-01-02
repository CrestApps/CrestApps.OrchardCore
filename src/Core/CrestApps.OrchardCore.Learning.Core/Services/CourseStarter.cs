using CrestApps.OrchardCore.Learning.Models;
using OrchardCore.ContentManagement;
using OrchardCore.Lists.Models;
using OrchardCore.Title.Models;

namespace CrestApps.OrchardCore.Learning.Core.Services;

/// <summary>
/// Starts a course with its outline in one action, with or without a first item.
/// </summary>
public sealed class CourseStarter
{
    private readonly IContentManager _contentManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="CourseStarter"/> class.
    /// </summary>
    /// <param name="contentManager">The content manager.</param>
    public CourseStarter(IContentManager contentManager)
    {
        _contentManager = contentManager;
    }

    /// <summary>
    /// Creates a course. With a first item, the item goes into the outline as a required one and both are published:
    /// the course can be taken as it is. Without one, the course stays a draft with an empty first section.
    /// </summary>
    /// <param name="title">The course's title.</param>
    /// <param name="sectionTitle">The title of the first section.</param>
    /// <param name="firstItem">The first item, not saved yet, or <see langword="null"/>.</param>
    /// <returns>The course.</returns>
    public async Task<ContentItem> StartAsync(string title, string sectionTitle, ContentItem firstItem = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        var course = await _contentManager.NewAsync(LearningConstants.ContentTypes.Course);
        course.DisplayText = title;
        course.Alter<TitlePart>(part => part.Title = title);
        await _contentManager.CreateAsync(course, VersionOptions.Draft);

        var section = new CourseSection { Id = "s1", Title = sectionTitle };

        if (firstItem is not null)
        {
            firstItem.Alter<ContainedPart>(part =>
            {
                part.ListContentItemId = course.ContentItemId;
                part.ListContentType = course.ContentType;
            });
            await _contentManager.CreateAsync(firstItem, VersionOptions.Published);
            section.Items.Add(new CourseOutlineItem { ContentItemId = firstItem.ContentItemId });
        }

        course.Alter<CourseOutlinePart>(part => part.Sections = [section]);
        await _contentManager.UpdateAsync(course);

        if (firstItem is not null)
        {
            await _contentManager.PublishAsync(course);
        }

        return course;
    }
}
