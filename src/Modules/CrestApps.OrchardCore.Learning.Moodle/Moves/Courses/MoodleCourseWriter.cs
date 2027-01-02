using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Courses;

/// <summary>
/// Changes a course the move brought. A later run still tells what a person changed from what the move did.
/// </summary>
internal sealed class MoodleCourseWriter
{
    private readonly IContentManager _contentManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleCourseWriter"/> class.
    /// </summary>
    /// <param name="contentManager">The content manager.</param>
    public MoodleCourseWriter(IContentManager contentManager)
    {
        _contentManager = contentManager;
    }

    /// <summary>
    /// Changes a course. A published course stays published, and a draft stays a draft.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <param name="moodleId">The course in Moodle.</param>
    /// <param name="courseId">The course here.</param>
    /// <param name="change">Changes it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> if the course is still there.</returns>
    public async Task<bool> ChangeAsync(MoodleCarryContext context, string moodleId, string courseId, Action<ContentItem> change, CancellationToken cancellationToken)
    {
        if (await _contentManager.GetAsync(courseId, VersionOptions.Latest) is not { } latest)
        {
            return false;
        }

        var before = MoodleCourseItems.GetVersion(latest);
        var draft = await ChangeAsync(latest, change);

        await context.AcceptVersionAsync(MoodleTables.Courses, moodleId, before, MoodleCourseItems.GetVersion(draft), cancellationToken);

        return true;
    }

    /// <summary>
    /// Changes an item of a course. A published item stays published, and a draft stays a draft.
    /// </summary>
    /// <param name="itemId">The item.</param>
    /// <param name="change">Changes it.</param>
    public async Task ChangeItemAsync(string itemId, Action<ContentItem> change)
    {
        if (await _contentManager.GetAsync(itemId, VersionOptions.Latest) is { } latest)
        {
            await ChangeAsync(latest, change);
        }
    }

    /// <summary>
    /// Publishes a course.
    /// </summary>
    /// <param name="context">The run.</param>
    /// <param name="moodleId">The course in Moodle.</param>
    /// <param name="courseId">The course here.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    public async Task<bool> PublishAsync(MoodleCarryContext context, string moodleId, string courseId, CancellationToken cancellationToken)
    {
        var course = await _contentManager.GetAsync(courseId, VersionOptions.Latest);
        var before = MoodleCourseItems.GetVersion(course);

        await _contentManager.PublishAsync(course);

        // A handler can refuse, for example because the plan of the site has no room for another course.
        if (!course.Published)
        {
            return false;
        }

        await context.AcceptVersionAsync(MoodleTables.Courses, moodleId, before, MoodleCourseItems.GetVersion(course), cancellationToken);

        return true;
    }

    private async Task<ContentItem> ChangeAsync(ContentItem latest, Action<ContentItem> change)
    {
        var isPublished = latest.Published;
        var draft = await _contentManager.GetAsync(latest.ContentItemId, VersionOptions.DraftRequired);

        change(draft);
        await _contentManager.UpdateAsync(draft);

        if (isPublished)
        {
            await _contentManager.PublishAsync(draft);
        }
        else
        {
            await _contentManager.SaveDraftAsync(draft);
        }

        return draft;
    }
}
