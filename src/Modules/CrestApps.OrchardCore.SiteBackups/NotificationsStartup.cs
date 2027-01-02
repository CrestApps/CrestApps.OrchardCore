using CrestApps.OrchardCore.SiteBackups.Core.Services;
using CrestApps.OrchardCore.SiteBackups.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.SiteBackups;

/// <summary>
/// Tells administrators about backups that failed, when the site has notifications.
/// </summary>
[RequireFeatures(SiteBackupsConstants.Features.SiteBackups, OrchardCoreFeatureIds.Notifications)]
public sealed class NotificationsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ISiteBackupAlertSender, SiteBackupNotificationSender>();
    }
}
