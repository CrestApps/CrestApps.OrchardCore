using CrestApps.OrchardCore.Users.Drivers;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Users;

/// <summary>
/// Adds Notifications to the user menu on the site's pages, for the site's Notifications page, where people who don't
/// use the admin read their Orchard Core notifications.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Notifications)]
public sealed class NotificationsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDisplayDriver<UserMenu, NotificationsUserMenuDisplayDriver>();
    }
}
