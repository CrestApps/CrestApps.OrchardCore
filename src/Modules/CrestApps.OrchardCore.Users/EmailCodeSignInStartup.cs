using CrestApps.OrchardCore.Users.Drivers;
using CrestApps.OrchardCore.Users.Services;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Users;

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
