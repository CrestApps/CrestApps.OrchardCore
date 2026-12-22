using CrestApps.OrchardCore.Banking.BankDebits.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Banking.BankDebits;

/// <summary>
/// Registers what other modules add to bank debits.
/// </summary>
public static class BankDebitsServiceCollectionExtensions
{
    /// <summary>
    /// Adds a provider that takes debits to the banks.
    /// </summary>
    /// <typeparam name="TProvider">The provider.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddBankDebitProvider<TProvider>(this IServiceCollection services)
        where TProvider : class, IBankDebitProvider
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IBankDebitProvider, TProvider>());

        return services;
    }

    /// <summary>
    /// Adds an observer of the debits' changes.
    /// </summary>
    /// <typeparam name="TObserver">The observer.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddBankDebitObserver<TObserver>(this IServiceCollection services)
        where TObserver : class, IBankDebitObserver
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IBankDebitObserver, TObserver>());

        return services;
    }
}
