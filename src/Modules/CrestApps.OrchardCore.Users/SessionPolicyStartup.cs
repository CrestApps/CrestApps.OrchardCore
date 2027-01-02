using CrestApps.OrchardCore.Users.Core;
using CrestApps.OrchardCore.Users.Drivers;
using CrestApps.OrchardCore.Users.Navigation;
using CrestApps.OrchardCore.Users.Services;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Users;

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
        // sign-in cookie is.
        services.Configure<AntiforgeryOptions>(options =>
        {
            if (options.Cookie.SecurePolicy == CookieSecurePolicy.None)
            {
                options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            }
        });
    }
}
