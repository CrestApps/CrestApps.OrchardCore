using CrestApps.OrchardCore.SiteLimits.Core.Services;
using CrestApps.OrchardCore.SiteLimits.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.SiteLimits;

/// <summary>
/// Notifies administrators when a limit is near or reached.
/// </summary>
[Feature(SiteLimitsConstants.Feature)]
[RequireFeatures(OrchardCoreFeatureIds.Users, OrchardCoreFeatureIds.Notifications)]
public sealed class NotificationsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddNotificationType(
            SiteLimitsConstants.LimitNotificationType,
            LocalizationSource.Create<NotificationsStartup>("Limits of the site's plan"),
            type => type.Description = LocalizationSource.Create<NotificationsStartup>("When a limit of the site's plan is nearly or fully used."));
        services.AddScoped<ISiteUsageWarningSender, SiteUsageNotificationSender>();
    }
}
