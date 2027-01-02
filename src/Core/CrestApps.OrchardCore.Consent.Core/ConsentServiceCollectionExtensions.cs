using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Consent.Core;
using CrestApps.OrchardCore.Consent.Core.Models;
using CrestApps.OrchardCore.Consent.Core.Services;
using CrestApps.OrchardCore.Consent.Grants;
using CrestApps.OrchardCore.Consent.StopRequests;
using CrestApps.OrchardCore.Consent.Unsubscribe;
using CrestApps.OrchardCore.Core;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the consent service and its sources.
/// </summary>
public static class ConsentServiceCollectionExtensions
{
    /// <summary>
    /// Adds the <see cref="IConsentService"/>.
    /// </summary>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddConsent(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<IConsentService, DefaultConsentService>();
        services.TryAddScoped<ConsentPurposeNames>();

        return services;
    }

    /// <summary>
    /// Adds the <see cref="IConsentService"/> and a consent source, once.
    /// </summary>
    /// <typeparam name="TSource">The source.</typeparam>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddConsentSource<TSource>(this IServiceCollection services)
        where TSource : class, IConsentSource
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddConsent();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IConsentSource, TSource>());

        return services;
    }

    /// <summary>
    /// Adds the store of opt-outs for one purpose recorded against an address, and its consent source. The host
    /// registers the index provider and the migration of <see cref="ConsentAddressOptOut"/>.
    /// </summary>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddConsentAddressOptOuts(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<IConsentAddressOptOutStore, ConsentAddressOptOutStore>();
        services.AddConsentSource<AddressOptOutConsentSource>();

        return services;
    }

    /// <summary>
    /// Adds the <see cref="IConsentGrantService"/>, which keeps the consents people gave. The host registers the index
    /// provider and the migration of <see cref="ConsentGrant"/>.
    /// </summary>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddConsentGrants(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddConsent();
        services.AddTenantRemoteAddressProtector();
        services.TryAddScoped<IConsentGrantService, DefaultConsentGrantService>();
        services.TryAddScoped<IStopRequestService, DefaultStopRequestService>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IConsentChangeOutbox, ConsentChangeOutbox>());
        services.AddLeasedWorkQueue<ConsentChangeWork>(options =>
        {
            options.CollectionName = ConsentChangeWork.CollectionName;
            options.MaxAttempts = ConsentChangeWork.MaxAttempts;
            options.RemoveCompletedItems = true;
        });
        services.AddLeasedWorkRunner<ConsentChangeWork, ConsentChangeWorkHandler>();

        return services;
    }

    /// <summary>
    /// Adds a source of how long an implied consent lasts, once.
    /// </summary>
    /// <typeparam name="TSource">The source.</typeparam>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddConsentTermSource<TSource>(this IServiceCollection services)
        where TSource : class, IConsentTermSource
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IConsentTermSource, TSource>());

        return services;
    }

    /// <summary>
    /// Registers an observer that is told when a person opts out or back in. It is told in the background and again when
    /// it fails.
    /// </summary>
    /// <typeparam name="TObserver">The observer.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddConsentChangeObserver<TObserver>(this IServiceCollection services)
        where TObserver : class, IConsentChangeObserver
    {
        ArgumentNullException.ThrowIfNull(services);

        if (!services.Any(descriptor => descriptor.ServiceType == typeof(IConsentChangeObserver) && descriptor.ImplementationType == typeof(TObserver)))
        {
            services.AddScoped<IConsentChangeObserver, TObserver>();
            services.AddSingleton(new ConsentChangeObserverDescriptor(typeof(TObserver).FullName));
        }

        return services;
    }

    /// <summary>
    /// Adds the <see cref="IUnsubscribeLinks"/> that create and read the signed links of the e-mail preferences page.
    /// </summary>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddUnsubscribeLinks(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSignedLinks();
        services.TryAddScoped<IUnsubscribeLinks, UnsubscribeLinks>();

        return services;
    }
}
