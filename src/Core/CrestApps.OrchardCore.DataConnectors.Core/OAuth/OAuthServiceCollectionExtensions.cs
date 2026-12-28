using CrestApps.OrchardCore.DataConnectors.OAuth;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the OAuth refresh tokens.
/// </summary>
public static class OAuthServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="OAuthRefreshTokenService"/> and the tenant's cache of access tokens. The feature that calls it
    /// depends on Orchard Core Secrets, where the refresh tokens are kept, and registers the HTTP client it names in its
    /// requests. It needs no Data Connectors feature, and can be called more than once.
    /// </summary>
    /// <param name="services">The tenant service collection.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddOAuthRefreshTokens(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<OAuthAccessTokenCache>();
        services.TryAddScoped<OAuthRefreshTokenService>();

        return services;
    }
}
