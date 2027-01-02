using CrestApps.OrchardCore.Parties;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Users.AccessReview;
using CrestApps.OrchardCore.Users.Core;
using CrestApps.OrchardCore.Users.Core.Handlers;
using CrestApps.OrchardCore.Users.Core.Models;
using CrestApps.OrchardCore.Users.Core.Services;
using CrestApps.OrchardCore.Users.Drivers;
using CrestApps.OrchardCore.Users.Endpoints;
using CrestApps.OrchardCore.Users.Filters;
using CrestApps.OrchardCore.Users.Indexes;
using CrestApps.OrchardCore.Users.Migrations;
using CrestApps.OrchardCore.Users.Models;
using CrestApps.OrchardCore.Users.Navigation;
using CrestApps.OrchardCore.Users.Recipes;
using CrestApps.OrchardCore.Users.Schemas;
using CrestApps.OrchardCore.Users.Services;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Throttling;
using OrchardCore.ContentFields.Drivers;
using OrchardCore.ContentFields.Fields;
using OrchardCore.ContentFields.Services;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.Contents.Drivers;
using OrchardCore.Contents.Models;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DataSources;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Environment.Shell;
using OrchardCore.Liquid;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes.Services;
using OrchardCore.Security.Permissions;
using OrchardCore.Users;
using OrchardCore.Users.Events;
using OrchardCore.Users.Handlers;
using OrchardCore.Users.Models;
using OrchardCore.Users.Services;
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

/// <summary>
/// Registers services and configuration for the Liquid feature.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Liquid)]
public sealed class LiquidStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddLiquidFilter<DisplayUserFullNameFilter>("display_name");
    }
}

/// <summary>
/// Registers services and configuration for the Caching feature.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DynamicCache)]
public sealed class CachingStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IUserEventHandler, DefaultUserEventHandler>();
    }
}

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

[Feature(UsersConstants.Feature.DisplayName)]
public sealed class DisplayNameStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddShapeTableProvider<DisplayNameShapeTableProvider>();

        var oldProvider = services.FirstOrDefault(x => x.ServiceType == typeof(IUserPickerResultProvider) && x.ImplementationType == typeof(DefaultUserPickerResultProvider));

        if (oldProvider is not null)
        {
            services.Remove(oldProvider);
        }

        services.AddScoped<IUserPickerResultProvider, DisplayNameUserPickerResultProvider>();

        services.AddDisplayNameProvider();
        services.AddContentPart<UserFullNamePart>();
        services.AddDisplayDriver<User, UserFullNamePartDisplayDriver>();

        services.AddDataMigration<UserFullNameMigrations>();
        services.AddIndexProvider<UserFullNameIndexProvider>();

        services.AddPermissionProvider<UserDisplayNamePermissionsProvider>();

        services.AddSiteDisplayDriver<DisplayNameSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(DisplayNameSettingsDisplayDriver.GroupId, UserPermissions.ManageDisplaySettings);
        services.AddNavigationProvider<UserDisplayNameAdminMenu>();

        services.AddContentField<UserPickerField>()
            .RemoveDisplayDriver<UserPickerFieldDisplayDriver>()
            .UseDisplayDriver<DisplayNameUserPickerFieldDisplayDriver>(d => !string.Equals(d, "UserNames", StringComparison.OrdinalIgnoreCase));

        services.AddContentPart<CommonPart>()
            .ForEditor<PermissionDefinedEditorDriver>(editor => editor == PermissionDefinedEditorDriver.PermissionDefinedEditor)
            .ForEditor<OwnerEditorDriver>(editor => string.IsNullOrWhiteSpace(editor) || editor.Equals("Standard", StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>
/// Registers services and configuration for the Users feature.
/// </summary>
[RequireFeatures(UserConstants.Features.Users)]
public sealed class UsersStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStepHandler, UpdateUserRecipeStepHandler>();
    }
}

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

/// <summary>
/// Registers recipe schema contributors for the DisplayName feature.
/// </summary>
[Feature(UsersConstants.Feature.DisplayName)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class DisplayNameRecipesSchemaStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IContentSchemaDefinition, UserFullNamePartSchemaDefinition>();
    }
}

/// <summary>
/// Signing in with an emailed code. The codes and the services it shares with the confirmation pages come from the
/// "Confirm email ownership" feature, which it depends on.
/// </summary>
[Feature(UsersConstants.Feature.EmailCodeSignIn)]
public sealed class EmailCodeSignInStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDisplayDriver<LoginForm, EmailCodeLoginFormDisplayDriver>();
        services.AddSingleton<EmailCodeSignInPages>();
    }
}

/// <summary>
/// The session and sign-in policy: idle and absolute session limits on the sign-in cookie, password rules and the
/// lockout after failed sign-ins. Who must sign in with two factors is Orchard Core's own login setting.
/// </summary>
[Feature(UsersConstants.Feature.SessionPolicy)]
public sealed class SessionPolicyStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddPermissionProvider<SessionPolicyPermissionProvider>();
        services.AddSiteDisplayDriver<SessionPolicySettingsDisplayDriver>();
        services.AddSiteSettingsPermission(SessionPolicySettingsDisplayDriver.GroupId, UserPermissions.ManageSessionPolicy);
        services.AddNavigationProvider<SessionPolicyAdminMenu>();
        services.AddTransient<IPostConfigureOptions<CookieAuthenticationOptions>, SessionPolicyCookieOptions>();
        services.AddTransient<IConfigureOptions<IdentityOptions>, SessionPolicyIdentityOptions>();

        // A live connection ends with the session that opened it, on every hub.
        services.AddSingleton(serviceProvider => new SessionConnections(
            TimeProvider.System,
            SessionActivity.InScopeOf(
                serviceProvider.GetRequiredService<IShellHost>(),
                serviceProvider.GetRequiredService<ShellSettings>(),
                serviceProvider.GetRequiredService<ILogger<SessionConnections>>())));
        services.AddSingleton<SessionConnectionHubFilter>();
        services.Configure<HubOptions>(options => options.AddFilter<SessionConnectionHubFilter>());

        // ASP.NET Core never marks the antiforgery cookie Secure; mark it Secure whenever the request is HTTPS, as the
        // sign-in cookie is (PSA lane hardening-2, ASVS 3.3.1).
        services.Configure<AntiforgeryOptions>(options =>
        {
            if (options.Cookie.SecurePolicy == CookieSecurePolicy.None)
            {
                options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            }
        });
    }
}

/// <summary>
/// Describes the session policy to CrestApps Recipes.
/// </summary>
[Feature(UsersConstants.Feature.SessionPolicy)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class SessionPolicyRecipesSchemaStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<ISiteSettingsSchemaDefinition, SessionPolicySettingsSchema>();
}

/// <summary>
/// The access review: its permission and its data source, for reports and data pipelines.
/// </summary>
[Feature(UsersConstants.Feature.AccessReview)]
public sealed class AccessReviewStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddPermissionProvider<AccessReviewPermissionProvider>();
        services.TryAddScoped<IAccessReviewSignIns, NoAccessReviewSignIns>();
        services.AddDataSource<AccessReviewDataSource>();
        services.AddScoped<IAccessReviewDataSet, AccessReviewUsersDataSet>();
        services.AddScoped<IAccessReviewDataSet, AccessReviewRolePermissionsDataSet>();
        services.AddScoped<IAccessReviewDataSet, AccessReviewMembershipsDataSet>();
    }
}

/// <summary>
/// Reads each user's last sign-in from the Audit Trail, where Orchard Core's Users Audit Trail feature records it.
/// </summary>
[Feature(UsersConstants.Feature.AccessReview)]
[RequireFeatures(OrchardCoreFeatureIds.AuditTrail)]
public sealed class AccessReviewAuditTrailStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.Replace(ServiceDescriptor.Scoped<IAccessReviewSignIns, AuditTrailAccessReviewSignIns>());
}
