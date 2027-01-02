using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Limits;
using CrestApps.OrchardCore.SiteLimits;
using CrestApps.OrchardCore.SiteLimits.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning;

/// <summary>
/// Counts the learners of a month and the published courses, and keeps a site within its plan.
/// </summary>
[RequireFeatures(SiteLimitsConstants.Feature)]
public sealed class SiteLimitsStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddScoped<SiteCalendar>();
        services.AddScoped<ActiveLearnerCounter>();
        services.AddScoped<LearnerUsageMeter>();
        services.AddScoped<ISiteUsageMeter>(provider => provider.GetRequiredService<LearnerUsageMeter>());
        services.AddEnrollmentGuard<LearnerLimitGuard>();

        services.AddSiteUsageMeter<PublishedCourseUsageMeter>();
        services.AddScoped(provider => new Lazy<ISiteLimitService>(provider.GetRequiredService<ISiteLimitService>));
        services.AddScoped<IContentHandler, PublishedCourseLimitHandler>();
    }
}
