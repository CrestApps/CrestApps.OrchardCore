using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.SiteLimits.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Learning.Limits;

/// <summary>
/// Counts the published courses.
/// </summary>
internal sealed class PublishedCourseUsageMeter : ISiteUsageMeter
{
    private readonly CourseLookup _courses;

    internal readonly IStringLocalizer S;

    public PublishedCourseUsageMeter(CourseLookup courses, IStringLocalizer<PublishedCourseUsageMeter> stringLocalizer)
    {
        _courses = courses;
        S = stringLocalizer;
    }

    public string Kind
        => LearningLimitKinds.PublishedCourses;

    public LocalizedString DisplayName
        => S["Published courses"];

    public LocalizedString Description
        => S["At the limit, no other course can be published. Courses can still be written and changed."];

    public async Task<long> MeasureAsync(CancellationToken cancellationToken = default)
        => await _courses.CountPublishedAsync(cancellationToken);
}
