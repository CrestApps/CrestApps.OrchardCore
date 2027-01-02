using CrestApps.OrchardCore.Users.Core.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using OrchardCore.Users.Services;

namespace CrestApps.OrchardCore.Users;

/// <summary>
/// Registers services and configuration for the UserOverride feature.
/// </summary>
[Feature(UsersConstants.Feature.DisplayName)]
[RequireFeatures(UserConstants.Features.Users)]
public sealed class UserOverrideStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddTransient<IUsersAdminListFilterProvider, DisplayNameUsersAdminListFilterProvider>();
        services.Configure<UsersAdminListFilterOptions>(options =>
        {
            options.TermName = DisplayNameUsersAdminListFilterProvider.DefaultTermName;
        });
    }
}
