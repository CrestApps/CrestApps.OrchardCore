using CrestApps.OrchardCore.Parties;
using CrestApps.OrchardCore.Users.Core;
using CrestApps.OrchardCore.Users.Core.Services;
using CrestApps.OrchardCore.Users.Drivers;
using CrestApps.OrchardCore.Users.Endpoints;
using CrestApps.OrchardCore.Users.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.DataSources;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Liquid;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using CrestApps.OrchardCore.Parties.Models;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Users;

/// <summary>
/// Registers services and configuration for this feature.
/// </summary>
public sealed class Startup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddUserCacheService();
        services.TryAddBasicDisplayNameProvider();
        services.AddUserSearchService();
        services.AddPasswordConfirmation();
        services.AddPartySource<UserPartySource>(PartyKinds.User, LocalizationSource.Create<Startup>("User"), UserSearchPermissions.SearchUsers);

        // A user is billed under their display name at their e-mail address, and acts for themselves.
        services.AddPartyBillingProfileSource<UserBillingProfileSource>();
        services.AddPartyMemberSource<UserPartyMemberSource>();
        services.AddPermissionProvider<UserSearchPermissionProvider>();
        services.AddDisplayDriver<UserMenu, DisplayNameUserMenuDisplayDriver>();
        // services.AddShapeTableProvider<NavbarShapeTableProvider>();
    }

    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        routes.AddUserSearchEndpoint();
    }
}
