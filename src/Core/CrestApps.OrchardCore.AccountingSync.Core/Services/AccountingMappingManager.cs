using CrestApps.Core.Services;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.AccountingSync.Core.Services;

/// <summary>
/// Manages the accounting mappings.
/// </summary>
public sealed class AccountingMappingManager : CatalogManager<AccountingMapping>, IAccountingMappingManager
{
    private readonly AccountingMappingStore _store;

    /// <summary>
    /// Initializes a new instance of the <see cref="AccountingMappingManager"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="handlers">The handlers.</param>
    /// <param name="logger">The logger.</param>
    public AccountingMappingManager(
        AccountingMappingStore store,
        IEnumerable<ICatalogEntryHandler<AccountingMapping>> handlers,
        ILogger<CatalogManager<AccountingMapping>> logger)
        : base(store, handlers, logger)
    {
        _store = store;
    }

    /// <inheritdoc/>
    public Task<AccountingMapping> FindAsync(string providerName, string kind, string localId, CancellationToken cancellationToken = default)
        => _store.FindAsync(providerName, kind, localId?.Trim(), cancellationToken);
}
