using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// The states' combined returns: withholding reported on a sales tax registration's return.
/// </summary>
public static class EmployerCombinedReturns
{
    /// <summary>
    /// Refuses a registration that puts a state's withholding on another place's return. One of a sales tax registration
    /// that isn't on the site yet, such as when a recipe adds employers first, is left alone: nothing is reported on it.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="context">The validation.</param>
    /// <param name="employer">The employer.</param>
    /// <param name="S">The localizer.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    internal static async Task ValidateAsync(IServiceProvider services, ValidatingContext<Employer> context, Employer employer, IStringLocalizer S, CancellationToken cancellationToken)
    {
        foreach (var registration in employer.Registrations ?? [])
        {
            if (string.IsNullOrEmpty(registration.CombinedReturnRegistrationId))
            {
                continue;
            }

            foreach (var store in services.GetServices<IMerchantTaxRegistrationStore>())
            {
                if (await store.FindByIdAsync(registration.CombinedReturnRegistrationId, cancellationToken) is { } salesTax
                    && !await IsOfAsync(services.GetService<INamedCatalog<TaxJurisdiction>>(), salesTax, registration.Jurisdiction, cancellationToken))
                {
                    context.Result.Fail(new ValidationResult(S["The withholding of {0} can't go on the return of {1}: choose a sales tax registration of the same state.", registration.Jurisdiction, salesTax.Name], [nameof(Employer.Registrations)]));
                }
            }
        }
    }

    /// <summary>
    /// Says whether a sales tax registration is of a state.
    /// </summary>
    /// <param name="jurisdictions">The tax jurisdictions.</param>
    /// <param name="registration">The sales tax registration.</param>
    /// <param name="state">The state's code, such as US-CO.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public static async Task<bool> IsOfAsync(ICatalog<TaxJurisdiction> jurisdictions, MerchantTaxRegistration registration, string state, CancellationToken cancellationToken = default)
        => jurisdictions is not null
            && !string.IsNullOrEmpty(registration?.JurisdictionId)
            && await jurisdictions.FindByIdAsync(registration.JurisdictionId, cancellationToken) is { Level: JurisdictionLevel.State } jurisdiction
            && (string.Equals(jurisdiction.Code?.Trim(), state, StringComparison.OrdinalIgnoreCase)
                || string.Equals($"{jurisdiction.Country?.Trim()}-{jurisdiction.Region?.Trim()}", state, StringComparison.OrdinalIgnoreCase));
}
