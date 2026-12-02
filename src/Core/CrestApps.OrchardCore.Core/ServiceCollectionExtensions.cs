using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Core.SourceAccess;
using CrestApps.OrchardCore.SensitiveData;
using CrestApps.OrchardCore.SourceAccess;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Core;

/// <summary>
/// Provides extension methods for service collection.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Adds the catalogs.
    /// </summary>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddCatalogs(this IServiceCollection services)
    {
        services.TryAddScoped(typeof(ICatalog<>), typeof(Catalog<>));
        services.TryAddScoped(typeof(INamedCatalog<>), typeof(NamedCatalog<>));
        services.TryAddScoped(typeof(ISourceCatalog<>), typeof(SourceCatalog<>));
        services.TryAddScoped(typeof(INamedSourceCatalog<>), typeof(NamedSourceCatalog<>));

        return services;
    }

    /// <summary>
    /// Adds the <see cref="SignedTokenService"/> and the <see cref="SiteUrlGenerator"/>, which create the signed,
    /// time-limited links a site sends to its customers.
    /// </summary>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddSignedLinks(this IServiceCollection services)
    {
        services.TryAddSingleton<SignedTokenService>();
        services.TryAddScoped<SiteUrlGenerator>();

        return services;
    }

    /// <summary>
    /// Adds the <see cref="ISensitiveValueProtector"/>, which protects the sensitive values records store, such as
    /// bank account numbers and tax numbers, with the tenant's data protection keys.
    /// </summary>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddSensitiveValueProtector(this IServiceCollection services)
    {
        services.TryAddSingleton<ISensitiveValueProtector, DataProtectionSensitiveValueProtector>();

        return services;
    }

    /// <summary>
    /// Adds the <see cref="IKeyedHasher"/>, which hashes personal values with a random key made once per tenant.
    /// </summary>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddKeyedHasher(this IServiceCollection services)
    {
        services.TryAddScoped<IKeyedHasher, KeyedHasher>();

        return services;
    }

    /// <summary>
    /// Adds the <see cref="IRemoteAddressProtector"/>, which keeps the network address of a request not at all, hashed
    /// with the tenant's key, as it is, or encrypted (<see cref="RemoteAddressStorageMode"/>), with the keyed hasher and
    /// the sensitive value protector it needs.
    /// </summary>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddRemoteAddressProtector(this IServiceCollection services)
    {
        services.AddSensitiveValueProtector();
        services.AddKeyedHasher();
        services.TryAddScoped<IRemoteAddressProtector, RemoteAddressProtector>();

        return services;
    }

    /// <summary>
    /// Adds the <see cref="ISourceAccessService"/>, which applies every <see cref="ISourceAccess"/> to the records a
    /// building block keeps for other modules' sources.
    /// </summary>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddSourceAccessService(this IServiceCollection services)
    {
        services.TryAddScoped<ISourceAccessService, SourceAccessService>();

        return services;
    }
}
