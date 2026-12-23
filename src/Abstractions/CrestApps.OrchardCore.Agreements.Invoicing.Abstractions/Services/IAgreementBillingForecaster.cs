using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Works out what the recurring lines of an agreement will be invoiced at, before there is an agreement: the same periods,
/// amounts and taxes its billing comes to, for a text a client agrees to.
/// </summary>
public interface IAgreementBillingForecaster
{
    /// <summary>
    /// Works out every charge of an agreement's recurring lines until a day, as if it were in force. A renewal leaves out
    /// what the agreement it renews billed already. Quantities that are counted, and tax rates, are today's.
    /// </summary>
    /// <param name="agreement">The agreement, which needs not be saved. It isn't changed.</param>
    /// <param name="until">The last day to look at, such as the agreement's last.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The charges, or why they can't be worked out.</returns>
    Task<AgreementBillingForecast> ForecastAsync(Agreement agreement, DateOnly until, CancellationToken cancellationToken = default);
}
