using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.SiteLimits.Core.Services;
using CrestApps.OrchardCore.SiteLimits.Navigation;
using CrestApps.OrchardCore.SiteLimits.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.BackgroundTasks;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.SiteLimits;

/// <summary>
/// Registers the limits of the site's plan and the page that shows them.
/// </summary>
[Feature(SiteLimitsConstants.Feature)]
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddScoped<SiteCalendar>();
        services.AddScoped<SitePlanLimits>();
        services.AddScoped<SiteLimitHolds>();
        services.AddScoped<ISiteLimitService, SiteLimitService>();
        services.AddScoped<SiteUsageWarner>();
        services.AddSingleton<IBackgroundTask, SiteUsageBackgroundTask>();
        services.AddPermissionProvider<SiteLimitsPermissionProvider>();
        services.AddNavigationProvider<SiteLimitsAdminMenu>();
    }
}
