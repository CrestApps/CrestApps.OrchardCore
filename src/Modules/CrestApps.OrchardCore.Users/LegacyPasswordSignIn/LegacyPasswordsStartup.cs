using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Users.Core.LegacyPasswords;
using CrestApps.OrchardCore.Users.LegacyPasswords;
using CrestApps.OrchardCore.Users.Migrations;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Modules;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Users.LegacyPasswordSignIn;

/// <summary>
/// Lets people who came from another system sign in with the password they had there. It wraps the password hasher, so it
/// runs after the other startups.
/// </summary>
[Feature(UsersConstants.Feature.LegacyPasswords)]
public sealed class LegacyPasswordsStartup : StartupBase
{
    private readonly IShellConfiguration _configuration;

    /// <summary>
    /// Initializes a new instance of the <see cref="LegacyPasswordsStartup"/> class.
    /// </summary>
    /// <param name="configuration">The tenant configuration.</param>
    public LegacyPasswordsStartup(IShellConfiguration configuration)
    {
        _configuration = configuration;
    }

    /// <inheritdoc/>
    public override int Order => ServiceDecorators.Order;

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<LegacyPasswordOptions>(_configuration.GetSection("CrestApps:Users:LegacyPasswords"));
        services.AddSingleton<ILegacyPasswordVerifier, BcryptPasswordVerifier>();
        services.AddSingleton<ILegacyPasswordVerifier, Sha512CryptPasswordVerifier>();
        services.AddScoped<LegacyPasswordService>();
        services.AddScoped<ILegacyPasswordService>(serviceProvider => serviceProvider.GetRequiredService<LegacyPasswordService>());
        services.AddIndexProvider<LegacyPasswordIndexProvider>();
        services.AddDataMigration<LegacyPasswordMigrations>();
        services.AddSingleton<IBackgroundTask, LegacyPasswordCleanupBackgroundTask>();

        ServiceDecorators.Decorate<IPasswordHasher<IUser>>(services, (serviceProvider, inner) => ActivatorUtilities.CreateInstance<LegacyPasswordHasher>(serviceProvider, inner));
    }
}
