using CrestApps.Core.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// The default <see cref="IIncomeTaxCoverageManager"/>.
/// </summary>
public sealed class IncomeTaxCoverageManager : CatalogManager<IncomeTaxCoverage>, IIncomeTaxCoverageManager
{
    private readonly IncomeTaxCoverageStore _store;

    /// <summary>
    /// Initializes a new instance of the <see cref="IncomeTaxCoverageManager"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="handlers">The handlers.</param>
    /// <param name="logger">The logger.</param>
    public IncomeTaxCoverageManager(IncomeTaxCoverageStore store, IEnumerable<ICatalogEntryHandler<IncomeTaxCoverage>> handlers, ILogger<CatalogManager<IncomeTaxCoverage>> logger)
        : base(store, handlers, logger)
    {
        _store = store;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<IncomeTaxCoverage>> ListAsync(CancellationToken cancellationToken = default)
        => [.. await _store.GetAllAsync(cancellationToken)];

    /// <inheritdoc />
    public Task<IncomeTaxCoverage> FindByTaxCodeAsync(string taxCode, CancellationToken cancellationToken = default)
        => string.IsNullOrWhiteSpace(taxCode) ? Task.FromResult<IncomeTaxCoverage>(null) : _store.FindByTaxCodeAsync(taxCode.Trim().ToUpperInvariant(), cancellationToken);
}
