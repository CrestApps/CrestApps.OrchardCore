using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Rules;
using CrestApps.OrchardCore.OutboundRules.Services;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers what a module adds to the outbound rules.
/// </summary>
public static class OutboundRulesServiceCollectionExtensions
{
    /// <summary>
    /// Registers a path that calls or texts people. The gate refuses a path that isn't registered.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="key">The path's key, such as <c>telephony.soft-phone</c>.</param>
    /// <param name="configure">Describes the path.</param>
    public static IServiceCollection AddOutboundSource(
        this IServiceCollection services,
        string key,
        Action<OutboundSource> configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(key);

        return services.Configure<OutboundSourceOptions>(options => options.Add(key, configure));
    }

    /// <summary>
    /// Registers a rule.
    /// </summary>
    /// <typeparam name="TRule">The rule's type.</typeparam>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddOutboundRule<TRule>(this IServiceCollection services)
        where TRule : class, IOutboundRule
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Singleton<IOutboundRule, TRule>());

        return services;
    }

    /// <summary>
    /// Registers a source of facts.
    /// </summary>
    /// <typeparam name="TSource">The source's type.</typeparam>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddOutboundFactSource<TSource>(this IServiceCollection services)
        where TSource : class, IOutboundFactSource
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IOutboundFactSource, TSource>());

        return services;
    }

    /// <summary>
    /// Registers a source of evidence about where a person can be.
    /// </summary>
    /// <typeparam name="TSource">The source's type.</typeparam>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddLocationEvidenceSource<TSource>(this IServiceCollection services)
        where TSource : class, ILocationEvidenceSource
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<ILocationEvidenceSource, TSource>());

        return services;
    }

    /// <summary>
    /// Registers a list of the numbers the site may show or send from.
    /// </summary>
    /// <typeparam name="TSource">The type.</typeparam>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddOutboundCallerIdSource<TSource>(this IServiceCollection services)
        where TSource : class, IOutboundCallerIdSource
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IOutboundCallerIdSource, TSource>());

        return services;
    }

    /// <summary>
    /// Registers a provider that says how a sending number is registered.
    /// </summary>
    /// <typeparam name="TSource">The type.</typeparam>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddSenderRegistrationProvider<TSource>(this IServiceCollection services)
        where TSource : class, ISenderRegistrationProvider
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<ISenderRegistrationProvider, TSource>());

        return services;
    }

    /// <summary>
    /// Registers a database of reassigned numbers.
    /// </summary>
    /// <typeparam name="TSource">The type.</typeparam>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddReassignedNumberProvider<TSource>(this IServiceCollection services)
        where TSource : class, IReassignedNumberProvider
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IReassignedNumberProvider, TSource>());

        return services;
    }

    /// <summary>
    /// Registers a source of the other numbers a person has.
    /// </summary>
    /// <typeparam name="TSource">The type.</typeparam>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddRelatedNumberSource<TSource>(this IServiceCollection services)
        where TSource : class, IRelatedNumberSource
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IRelatedNumberSource, TSource>());

        return services;
    }

    /// <summary>
    /// Registers somebody who is told when the rules refuse a contact.
    /// </summary>
    /// <typeparam name="TObserver">The type.</typeparam>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddOutboundRefusalObserver<TObserver>(this IServiceCollection services)
        where TObserver : class, IOutboundRefusalObserver
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IOutboundRefusalObserver, TObserver>());

        return services;
    }

    /// <summary>
    /// Registers a kind of campaign whose contacts can be checked ahead of time.
    /// </summary>
    /// <typeparam name="TSource">The type.</typeparam>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddOutboundPreviewSource<TSource>(this IServiceCollection services)
        where TSource : class, IOutboundPreviewSource
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IOutboundPreviewSource, TSource>());

        return services;
    }

    /// <summary>
    /// Registers what names a kind of campaign.
    /// </summary>
    /// <typeparam name="TSource">The type.</typeparam>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddOutboundCampaignNameSource<TSource>(this IServiceCollection services)
        where TSource : class, IOutboundCampaignNameSource
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IOutboundCampaignNameSource, TSource>());

        return services;
    }
}
