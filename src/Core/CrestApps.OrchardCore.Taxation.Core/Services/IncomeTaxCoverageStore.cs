using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// Stores the taxes a site is expected to have rules for in the Income Tax collection.
/// </summary>
public sealed class IncomeTaxCoverageStore : DocumentCatalog<IncomeTaxCoverage, IncomeTaxCoverageIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="IncomeTaxCoverageStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public IncomeTaxCoverageStore(ISession session)
        : base(session)
    {
        CollectionName = TaxationConstants.IncomeTaxCollectionName;
    }

    /// <summary>
    /// Finds a tax by its code.
    /// </summary>
    /// <param name="taxCode">The code, in upper case.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The tax, or <see langword="null"/>.</returns>
    public Task<IncomeTaxCoverage> FindByTaxCodeAsync(string taxCode, CancellationToken cancellationToken = default)
        => Session.Query<IncomeTaxCoverage, IncomeTaxCoverageIndex>(index => index.TaxCode == taxCode, collection: CollectionName).FirstOrDefaultAsync(cancellationToken);
}
