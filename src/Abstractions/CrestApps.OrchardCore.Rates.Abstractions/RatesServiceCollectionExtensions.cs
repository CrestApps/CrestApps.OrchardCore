using CrestApps.OrchardCore.Rates.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Rates;

/// <summary>
/// Registration helpers for modules that build on Rates.
/// </summary>
public static class RatesServiceCollectionExtensions
{
    /// <summary>
    /// Registers a usage: something that tells what uses a work role or a rate card, so one in use isn't deleted.
    /// </summary>
    /// <typeparam name="TUsage">The usage.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddRateUsage<TUsage>(this IServiceCollection services)
        where TUsage : class, IRateUsage
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IRateUsage, TUsage>());

        return services;
    }

    /// <summary>
    /// Adds a kind of scope rate cards can have, such as projects, with the provider that finds and names its records.
    /// </summary>
    /// <typeparam name="TProvider">The provider of the scope's records.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="scopeKind">The scope kind, such as <see cref="RatesConstants.ScopeKinds.Project"/>.</param>
    /// <param name="displayName">The name people see, such as "Project".</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddRateScope<TProvider>(this IServiceCollection services, string scopeKind, LocalizationSource displayName)
        where TProvider : class, IRateScopeProvider
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(scopeKind);
        ArgumentNullException.ThrowIfNull(displayName);

        services.Configure<RateScopeOptions>(options => options.Scopes[scopeKind] = displayName);
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IRateScopeProvider, TProvider>());

        return services;
    }
}
