using CrestApps.Core.Services;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// Registers the layouts of the agencies' files.
/// </summary>
public static class PayrollFileLayoutsServiceCollectionExtensions
{
    /// <summary>
    /// Registers the store and the manager.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddPayrollFileLayoutsCore(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<PayrollFileLayoutStore>();
        services.TryAddScoped<IPayrollFileLayoutManager, PayrollFileLayoutManager>();
        services.TryAddScoped<ICatalogManager<PayrollFileLayout>>(serviceProvider => serviceProvider.GetRequiredService<IPayrollFileLayoutManager>());

        return services;
    }
}
