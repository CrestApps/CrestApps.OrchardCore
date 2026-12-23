using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// Helps options that hold a credential, such as the API key of a payment provider, to recover when the secret that holds
/// it couldn't be read.
/// </summary>
public static class SecretOptionsExtensions
{
    /// <summary>
    /// Has <see cref="IOptionsMonitor{TOptions}"/> keep the options in a <see cref="SecretOptionsCache{TOptions}"/>.
    /// </summary>
    /// <typeparam name="TOptions">The options type.</typeparam>
    /// <param name="services">The service collection.</param>
    public static IServiceCollection AddSecretOptionsCache<TOptions>(this IServiceCollection services)
        where TOptions : class
    {
        services.TryAddSingleton<SecretOptionsCache<TOptions>>();
        services.AddSingleton<IOptionsMonitorCache<TOptions>>(provider => provider.GetRequiredService<SecretOptionsCache<TOptions>>());

        return services;
    }

    /// <summary>
    /// Reads a credential as <see cref="StoredSecretExtensions.ReadSecret"/> does, for the options it is kept in. When it is in
    /// a secret that can't be read, the options are built again after <see cref="SecretOptionsCache{TOptions}.RetryAfter"/>.
    /// </summary>
    /// <typeparam name="TOptions">The options type.</typeparam>
    /// <param name="services">The tenant's services.</param>
    /// <param name="purpose">The data protection purpose of the protected value.</param>
    /// <param name="stored">The stored credential.</param>
    /// <param name="logger">The logger the reason is written to.</param>
    /// <returns>The credential in clear text, or <see langword="null"/>.</returns>
    public static string ReadOptionsSecret<TOptions>(
        this IServiceProvider services,
        string purpose,
        StoredSecret stored,
        ILogger logger)
        where TOptions : class
    {
        var value = services.ReadSecret(purpose, stored, logger);

        if (value is null && !string.IsNullOrWhiteSpace(stored.SecretName))
        {
            services.GetService<SecretOptionsCache<TOptions>>()?.RetryLater();
        }

        return value;
    }
}
