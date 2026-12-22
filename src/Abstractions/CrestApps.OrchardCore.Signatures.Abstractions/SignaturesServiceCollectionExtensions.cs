using CrestApps.OrchardCore.Signatures.Services;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers what other modules add to the Signatures building block.
/// </summary>
public static class SignaturesServiceCollectionExtensions
{
    /// <summary>
    /// Registers an observer of signature requests.
    /// </summary>
    /// <typeparam name="TObserver">The observer.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddSignatureObserver<TObserver>(this IServiceCollection services)
        where TObserver : class, ISignatureObserver
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<ISignatureObserver, TObserver>());

        return services;
    }

    /// <summary>
    /// Registers what decides who may manage the signature requests of a kind of record.
    /// </summary>
    /// <typeparam name="TProvider">The provider.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddSignatureOwnerProvider<TProvider>(this IServiceCollection services)
        where TProvider : class, ISignatureOwnerProvider
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<ISignatureOwnerProvider, TProvider>());

        return services;
    }

    /// <summary>
    /// Registers a contributor to the certificate of a signed document.
    /// </summary>
    /// <typeparam name="TContributor">The contributor.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddSignatureCertificateContributor<TContributor>(this IServiceCollection services)
        where TContributor : class, ISignatureCertificateContributor
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<ISignatureCertificateContributor, TContributor>());

        return services;
    }

    /// <summary>
    /// Registers what removes a module's personal data from a signature request that was never signed.
    /// </summary>
    /// <typeparam name="TEraser">The eraser.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddSignatureRequestEraser<TEraser>(this IServiceCollection services)
        where TEraser : class, ISignatureRequestEraser
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<ISignatureRequestEraser, TEraser>());

        return services;
    }
}
