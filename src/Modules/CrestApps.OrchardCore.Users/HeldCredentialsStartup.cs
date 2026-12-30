using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Users.Core;
using CrestApps.OrchardCore.Users.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Users.Services;

namespace CrestApps.OrchardCore.Users;

/// <summary>
/// Holds back a password nobody proved is the owner's where it is checked without the sign-in page, such as the OpenID
/// server's password grant. It wraps Orchard Core's user service, so it runs after the other startups.
/// </summary>
[Feature(UsersConstants.Feature.EmailOwnership)]
public sealed class HeldCredentialsStartup : StartupBase
{
    /// <inheritdoc/>
    public override int Order => ServiceDecorators.Order;

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        ServiceDecorators.Decorate<IUserService>(services, (serviceProvider, inner) => ActivatorUtilities.CreateInstance<HeldCredentialsUserService>(serviceProvider, inner));
    }
}
