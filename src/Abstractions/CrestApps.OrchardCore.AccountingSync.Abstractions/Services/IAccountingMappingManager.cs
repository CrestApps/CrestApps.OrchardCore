using CrestApps.Core.Services;
using CrestApps.OrchardCore.AccountingSync.Models;

namespace CrestApps.OrchardCore.AccountingSync.Services;

/// <summary>
/// Manages the accounting mappings. Saving runs the mapping handlers, which keep one mapping per record of the site and
/// provider.
/// </summary>
public interface IAccountingMappingManager : ICatalogManager<AccountingMapping>
{
    /// <summary>
    /// Finds the mapping of one of the site's records for a provider.
    /// </summary>
    /// <param name="providerName">The provider.</param>
    /// <param name="kind">The kind of mapping (<see cref="AccountingSyncConstants.MappingKinds"/>).</param>
    /// <param name="localId">The site's record.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The mapping, or <see langword="null"/>.</returns>
    Task<AccountingMapping> FindAsync(string providerName, string kind, string localId, CancellationToken cancellationToken = default);
}
