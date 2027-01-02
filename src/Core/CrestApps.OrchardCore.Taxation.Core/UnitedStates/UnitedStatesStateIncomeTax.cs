using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Taxation.Core.UnitedStates;

/// <summary>
/// The states' income taxes on wages: the shared formula.
/// </summary>
public static class UnitedStatesStateIncomeTax
{
    /// <summary>
    /// Registers the states' withholding method.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddUnitedStatesStateIncomeTax(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddIncomeTaxWithholdingMethod<UnitedStatesStateFormulaWithholdingMethod>();

        return services;
    }
}
