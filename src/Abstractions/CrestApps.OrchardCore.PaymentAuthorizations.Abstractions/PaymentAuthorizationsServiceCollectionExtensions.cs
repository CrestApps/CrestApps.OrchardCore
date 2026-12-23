using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Localization;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// The registrations modules built on Payment Authorizations use.
/// </summary>
public static class PaymentAuthorizationsServiceCollectionExtensions
{
    /// <summary>
    /// Adds a payment rail a payer can authorize charges on. An authorization on a rail nobody registers never matches.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="key">The key of the rail, kept on every authorization.</param>
    /// <param name="displayName">The name shown to people.</param>
    /// <param name="defaultText">The text payers sign until the site writes its own, in Liquid. It is a draft to review with an attorney.</param>
    /// <param name="defaultTextVersion">The version of the default text; raise it with every change of the text.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddPaymentAuthorizationRail(
        this IServiceCollection services,
        string key,
        LocalizationSource displayName,
        string defaultText,
        int defaultTextVersion = 1)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(displayName);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultText);

        services.Configure<PaymentAuthorizationRailOptions>(options => options.Rails[key] = new PaymentAuthorizationRail
        {
            Key = key,
            DisplayName = displayName,
            DefaultText = defaultText,
            DefaultTextVersion = defaultTextVersion,
        });

        return services;
    }

    /// <summary>
    /// Adds an observer told when an authorization is granted, revoked or ends.
    /// </summary>
    /// <typeparam name="TObserver">The observer.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddPaymentAuthorizationObserver<TObserver>(this IServiceCollection services)
        where TObserver : class, IPaymentAuthorizationObserver
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPaymentAuthorizationObserver, TObserver>());

        return services;
    }
}
