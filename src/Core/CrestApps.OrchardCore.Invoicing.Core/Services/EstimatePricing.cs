using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using OrchardCore.Settings;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// Works out what an estimate comes to, with the rules of the site's business documents.
/// </summary>
public sealed class EstimatePricing
{
    private readonly IDocumentCalculator _calculator;
    private readonly IEnumerable<IEstimateLinePricer> _pricers;
    private readonly ISiteService _siteService;

    /// <summary>
    /// Initializes a new instance of the <see cref="EstimatePricing"/> class.
    /// </summary>
    public EstimatePricing(
        IDocumentCalculator calculator,
        IEnumerable<IEstimateLinePricer> pricers,
        ISiteService siteService)
    {
        _calculator = calculator;
        _pricers = pricers;
        _siteService = siteService;
    }

    /// <summary>
    /// Gets the settings of the site's business documents.
    /// </summary>
    /// <returns>The settings.</returns>
    public Task<InvoicingSettings> GetSettingsAsync()
        => _siteService.GetSettingsAsync<InvoicingSettings>();

    /// <summary>
    /// Prices the lines, then works the totals out.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <param name="settings">The settings.</param>
    /// <param name="issueDate">The day the prices and taxes are of.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    public Task PriceAsync(Estimate estimate, InvoicingSettings settings, DateOnly? issueDate, CancellationToken cancellationToken = default)
        => EstimateCalculation.ApplyAsync(_calculator, _pricers, estimate, settings, issueDate, cancellationToken);

    /// <summary>
    /// Works the totals out again with the prices the lines have.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    public async Task RecalculateAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => await EstimateCalculation.ApplyAsync(_calculator, estimate, await GetSettingsAsync(), estimate.IssueDate, cancellationToken);

    /// <summary>
    /// Works the totals of an invoice made from an estimate out.
    /// </summary>
    /// <param name="invoice">The invoice.</param>
    /// <param name="settings">The settings.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    public Task CalculateAsync(Invoice invoice, InvoicingSettings settings, CancellationToken cancellationToken = default)
        => InvoiceCalculation.ApplyAsync(_calculator, invoice, settings, issueDate: null, cancellationToken);
}
