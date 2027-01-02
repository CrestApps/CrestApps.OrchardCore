using CrestApps.OrchardCore.Users.Core;
using CrestApps.OrchardCore.Users.Drivers;
using CrestApps.OrchardCore.Users.Filters;
using CrestApps.OrchardCore.Users.Models;
using CrestApps.OrchardCore.Users.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Users;

/// <summary>
/// Registers services and configuration for the Avatar feature.
/// </summary>
[Feature(UsersConstants.Feature.Avatars)]
public sealed class AvatarStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddShapeTableProvider<AvatarShapeTableProvider>();

        services.AddContentPart<UserAvatarPart>();
        services.AddScoped<IDisplayDriver<User>, UserAvatarPartDisplayDriver>();
        services.AddScoped<IUserAvatarProvider, UserAvatarProvider>();
        services.AddResourceConfiguration<AvatarResourceManagementOptionsConfiguration>();
        services.Configure<MvcOptions>(options =>
        {
            options.Filters.Add<AvatarStylesFilter>();
        });

        services.AddPermissionProvider<AvatarPermissionsProvider>();
        services.AddNavigationProvider<AvatarAdminMenu>();
        services.AddTransient<IConfigureOptions<UserAvatarOptions>, UserAvatarOptionsConfiguration>();
        services.AddSignalOptionsChangeTokenSource<UserAvatarOptions>();
        services.AddSiteDisplayDriver<UserAvatarOptionsDisplayDriver>();
        services.AddSiteSettingsPermission(UserAvatarOptionsDisplayDriver.GroupId, UserPermissions.ManageAvatarSettings);
    }
}
