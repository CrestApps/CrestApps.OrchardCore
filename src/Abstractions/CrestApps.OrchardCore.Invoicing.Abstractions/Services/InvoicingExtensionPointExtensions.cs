using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// Registers estimate conversion targets and invoice grouping policies.
/// </summary>
public static class InvoicingExtensionPointExtensions
{
    /// <summary>
    /// Adds an estimate conversion target.
    /// </summary>
    /// <typeparam name="TTarget">The target.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddEstimateConversionTarget<TTarget>(this IServiceCollection services)
        where TTarget : class, IEstimateConversionTarget
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IEstimateConversionTarget, TTarget>());

        return services;
    }

    /// <summary>
    /// Adds an invoice grouping policy.
    /// </summary>
    /// <typeparam name="TPolicy">The policy.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddInvoiceGroupingPolicy<TPolicy>(this IServiceCollection services)
        where TPolicy : class, IInvoiceGroupingPolicy
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IInvoiceGroupingPolicy, TPolicy>());

        return services;
    }
}
