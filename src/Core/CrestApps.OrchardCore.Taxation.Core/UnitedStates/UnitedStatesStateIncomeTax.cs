using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Taxation.Core.UnitedStates;

/// <summary>
/// The states' income taxes on wages: the shared formula, every state's withholding certificate, the agreements between
/// states and the taxes a site is expected to have a rule for.
/// </summary>
public static class UnitedStatesStateIncomeTax
{
    /// <summary>
    /// Gets the states, the district and the territories that tax wages. The others (Alaska, Florida, Nevada, New
    /// Hampshire, South Dakota, Tennessee, Texas, Washington and Wyoming) have no income tax to withhold.
    /// </summary>
    public static IReadOnlyList<string> States { get; } =
    [
        "AL", "AR", "AZ", "CA", "CO", "CT", "DC", "DE", "GA", "HI", "IA", "ID", "IL", "IN", "KS", "KY", "LA", "MA", "MD", "ME", "MI", "MN",
        "MO", "MS", "MT", "NC", "ND", "NE", "NJ", "NM", "NY", "OH", "OK", "OR", "PA", "PR", "RI", "SC", "UT", "VA", "VT", "WI", "WV",
    ];

    /// <summary>
    /// Registers the states' withholding method, certificates, agreements and coverage.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddUnitedStatesStateIncomeTax(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddIncomeTaxWithholdingMethod<UnitedStatesStateFormulaWithholdingMethod>();
        services.AddUnitedStatesReciprocity();

        foreach (var certificate in UnitedStatesStateCertificates.Create())
        {
            services.AddElectionFieldSet(certificate);
        }

        foreach (var state in States)
        {
            services.AddIncomeTaxCoverage($"{UnitedStatesIncomeTax.Jurisdiction}-{state}", IncomeTaxCategories.IncomeTax, $"{UnitedStatesIncomeTax.Jurisdiction}-{state}-SIT");
        }

        return services;
    }
}
