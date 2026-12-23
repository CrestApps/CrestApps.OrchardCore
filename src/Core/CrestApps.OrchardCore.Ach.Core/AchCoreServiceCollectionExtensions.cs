using CrestApps.OrchardCore.Ach.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Ach;

/// <summary>
/// Registers the ACH library.
/// </summary>
public static class AchCoreServiceCollectionExtensions
{
    /// <summary>
    /// Registers the Nacha file writer and reader, the return classifier, the Federal Reserve banking calendar and the
    /// manual file transport, once however many modules call it. A module replaces a service by registering its own
    /// first, and adds a transport with <see cref="AddAchFileTransport{TTransport}(IServiceCollection)"/>.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddAchCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<IAchFileWriter, AchFileWriter>();
        services.TryAddSingleton<IAchFileReader, AchFileReader>();
        services.TryAddSingleton<IAchReturnClassifier, AchReturnClassifier>();
        services.TryAddSingleton<IBankingCalendar, FederalReserveBankingCalendar>();
        services.AddAchFileTransport<ManualAchFileTransport>();

        return services;
    }

    /// <summary>
    /// Adds a file transport, once.
    /// </summary>
    /// <typeparam name="TTransport">The transport.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddAchFileTransport<TTransport>(this IServiceCollection services)
        where TTransport : class, IAchFileTransport
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAchFileTransport, TTransport>());

        return services;
    }
}
