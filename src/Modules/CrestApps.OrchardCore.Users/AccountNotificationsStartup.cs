using CrestApps.OrchardCore.Users.Navigation;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Users;

/// <summary>
/// Adds the site's Notifications page to the account menu.
/// </summary>
[Feature(UsersConstants.Feature.Account)]
[RequireFeatures(OrchardCoreFeatureIds.Notifications)]
public sealed class AccountNotificationsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddNavigationProvider<Navigation.NotificationsAccountMenu>();
    }
}
