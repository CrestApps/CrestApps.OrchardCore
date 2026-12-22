using CrestApps.OrchardCore.Agreements.Models;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers what a billing feature does for agreements.
/// </summary>
public static class AgreementBillingServiceCollectionExtensions
{
    /// <summary>
    /// Says which terms of agreements the feature bills, so their editors show them and agreements may have them.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="configure">Turns on the terms the feature bills.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddAgreementBilling(this IServiceCollection services, Action<AgreementBillingOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        services.Configure(configure);

        return services;
    }
}
