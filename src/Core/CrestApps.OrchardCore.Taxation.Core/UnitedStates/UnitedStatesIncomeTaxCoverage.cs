using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Taxation.Core.UnitedStates;

/// <summary>
/// The taxes on wages the United States Income Tax recipes have rules for.
/// </summary>
public static class UnitedStatesIncomeTaxCoverage
{
    /// <summary>
    /// Says which federal taxes the pack ships rules for, so an employer registered in US without them is told.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddUnitedStatesIncomeTaxCoverage(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddIncomeTaxCoverage(UnitedStatesIncomeTax.Jurisdiction, IncomeTaxCategories.IncomeTax, "US-FIT");
        services.AddIncomeTaxCoverage(UnitedStatesIncomeTax.Jurisdiction, IncomeTaxCategories.SocialInsurance, "US-SS-EE", "US-SS-ER", "US-MED-EE", "US-MED-ER", "US-MED-ADD");
        services.AddIncomeTaxCoverage(UnitedStatesIncomeTax.Jurisdiction, IncomeTaxCategories.Unemployment, "US-FUTA");
        services.AddIncomeTaxCoverage(UnitedStatesIncomeTax.Jurisdiction, IncomeTaxCategories.ContractorWithholding, "US-BWH");

        return services;
    }
}
