using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Works out what an agreement will be invoiced at, with the same periods, amounts and taxes its billing comes to: before
/// there is an agreement, for a text a client agrees to, and for one that is being billed.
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

    /// <summary>
    /// Works out what a saved agreement will be invoiced for until a day, less what was billed of it already: everything its
    /// billing bills, with the taxes, and what it doesn't bill, with why. Nothing is saved. The hours past what is included
    /// are in it once their period is closed. It reads what is committed, in a unit of work of its own.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="until">The last day to look at; today or later.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What is to come, or <see langword="null"/> when the agreement doesn't exist.</returns>
    Task<AgreementBillingPreview> PreviewAsync(string agreementId, DateOnly until, CancellationToken cancellationToken = default);
}
