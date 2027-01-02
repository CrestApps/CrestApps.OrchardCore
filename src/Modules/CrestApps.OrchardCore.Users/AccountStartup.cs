using CrestApps.OrchardCore.Users.Drivers;
using CrestApps.OrchardCore.Users.Navigation;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Users;

/// <summary>
/// Registers services and configuration for the DisplayName feature.
/// </summary>
/// <summary>
/// Registers the "my account" area: its home page's menu item and the user menu's link to it.
/// </summary>
[Feature(UsersConstants.Feature.Account)]
public sealed class AccountStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddNavigationProvider<Navigation.AccountHomeMenu>();
        services.AddDisplayDriver<UserMenu, AccountUserMenuDisplayDriver>();
    }
}
