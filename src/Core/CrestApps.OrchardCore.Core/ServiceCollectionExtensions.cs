using CrestApps.Core;
using CrestApps.Core.Data.YesSql.Services;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.AdminLists;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Core.SourceAccess;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.SensitiveData;
using CrestApps.OrchardCore.SourceAccess;
using Microsoft.Extensions.Compliance.Redaction;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;
using CoreKeyedHashKeyStore = CrestApps.Core.Security.IKeyedHashKeyStore;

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
    /// Adds what the pages of an admin list take: <see cref="AdminListShapes"/> for the pager and the filters, and
    /// <see cref="ModelEditor{TModel}"/> for an editor built by display drivers.
    /// </summary>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddAdminLists(this IServiceCollection services)
    {
        services.TryAddScoped<AdminListShapes>();
        services.TryAddScoped(typeof(ModelEditor<>));

        return services;
    }

    /// <summary>
    /// Adds the <see cref="UserPrincipals"/>, which tell what a user who isn't signed in to the request may do.
    /// </summary>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddUserPrincipals(this IServiceCollection services)
    {
        services.TryAddScoped<UserPrincipals>();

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
    /// Adds the <see cref="IRedactorProvider"/> a feature erases personal data from its logs with, such as the phone
    /// numbers and e-mail addresses classified with <see cref="LogDataClassifications.AddressSet"/>. Services ask for it
    /// with the key <see cref="LogDataClassifications.RedactorProviderKey"/>.
    /// </summary>
    /// <remarks>
    /// Used instead of <c>AddRedaction</c>, which also adds its redactors to the tenant's list of <see cref="Redactor"/>
    /// services. Orchard Core's Users Audit Trail fills that list with redactors of its own and keys it by type name, so a
    /// second one of a type fails its settings page and loses the events of created and updated users. The provider has a
    /// key because the tenant's own <see cref="IRedactorProvider"/> belongs to whoever registers it first, and may erase
    /// nothing.
    /// </remarks>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddLogRedaction(this IServiceCollection services)
    {
        services.TryAddKeyedSingleton<IRedactorProvider, LogRedactorProvider>(LogDataClassifications.RedactorProviderKey);

        return services;
    }

    /// <summary>
    /// Adds CrestApps.Core's <see cref="CrestApps.Core.Security.IRemoteAddressProtector"/> and
    /// <see cref="CrestApps.Core.Security.IKeyedHasher"/> for a tenant: the hash key is kept in the tenant's database
    /// instead of in memory, and is loaded once the tenant has started (<see cref="KeyedHashKeyTenantEvents"/>). As in
    /// CrestApps.Core, a key that can no longer be decrypted is replaced, so hashing, and the AI chat that needs it, keep
    /// working when the Data Protection keys are lost; only hashes stored before that stop matching.
    /// </summary>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddTenantRemoteAddressProtector(this IServiceCollection services)
    {
        services.AddCoreRemoteAddressProtector();
        services.Replace(ServiceDescriptor.Singleton<CoreKeyedHashKeyStore, YesSqlKeyedHashKeyStore>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IModularTenantEvents, KeyedHashKeyTenantEvents>());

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
