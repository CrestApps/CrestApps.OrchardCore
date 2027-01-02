using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.SiteLimits.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.DisplayManagement.ModelBinding;

namespace CrestApps.OrchardCore.Learning.Limits;

/// <summary>
/// Keeps another course from being published once the plan's are used. A course that is published already can be changed.
/// </summary>
internal sealed class PublishedCourseLimitHandler : ContentHandlerBase
{
    private readonly Lazy<ISiteLimitService> _limits;
    private readonly IUpdateModelAccessor _updateModelAccessor;

    internal readonly IStringLocalizer S;

    // The limits are read late: the content manager needs this handler, and a meter may need the content manager.
    public PublishedCourseLimitHandler(
        Lazy<ISiteLimitService> limits,
        IUpdateModelAccessor updateModelAccessor,
        IStringLocalizer<PublishedCourseLimitHandler> stringLocalizer)
    {
        _limits = limits;
        _updateModelAccessor = updateModelAccessor;
        S = stringLocalizer;
    }

    public override async Task PublishingAsync(PublishContentContext context)
    {
        if (context.PreviousItem is not null || !context.ContentItem.Has<CoursePart>())
        {
            return;
        }

        var check = await _limits.Value.CheckAsync(LearningLimitKinds.PublishedCourses);

        if (check.IsAllowed)
        {
            return;
        }

        context.Cancel = true;
        _updateModelAccessor.ModelUpdater?.ModelState.AddModelError(string.Empty, check.IsBusy
            ? S["Other courses are being published right now. Try again."]
            : S.Plural(
                (int)Math.Min(check.Usage.Limit ?? 0, int.MaxValue),
                "The plan of this site has 1 published course, and it is used. Save a draft, or unpublish the other course first.",
                "The plan of this site has {0} published courses, and all are used. Save a draft, or unpublish another course first."));
    }
}
