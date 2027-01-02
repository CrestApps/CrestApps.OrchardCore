using CrestApps.OrchardCore.Core.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.AccountingSync.Core.Providers;

/// <summary>
/// Registers what an accounting package's provider calls its API with.
/// </summary>
public static class AccountingApiClientServiceCollectionExtensions
{
    /// <summary>
    /// Registers the API client, the OAuth refresh tokens and the package's egress guarded HTTP client. No resilience
    /// handler is added: a failed call is retried by the sync's queue, with back-off, and every write carries an
    /// idempotency key.
    /// </summary>
    /// <param name="services">The tenant service collection.</param>
    /// <param name="httpClientName">The name of the package's HTTP client.</param>
    public static IServiceCollection AddAccountingApiClient(this IServiceCollection services, string httpClientName)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(httpClientName);

        services.AddOAuthRefreshTokens();
        services.TryAddScoped<AccountingApiClient>();
        services.AddEgressGuardedHttpClient(httpClientName, client => client.Timeout = TimeSpan.FromSeconds(60));

        return services;
    }
}
