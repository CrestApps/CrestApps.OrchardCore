using CrestApps.OrchardCore.AccountingSync.Core.Indexes;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;

namespace CrestApps.OrchardCore.AccountingSync.Core.Services;

/// <summary>
/// Keeps the accounting mappings in the <c>AccountingSync</c> collection.
/// </summary>
public sealed class AccountingMappingStore : DocumentCatalog<AccountingMapping, AccountingMappingIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AccountingMappingStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public AccountingMappingStore(ISession session)
        : base(session)
    {
        CollectionName = AccountingSyncConstants.CollectionName;
    }

    /// <summary>
    /// Finds the mapping of one of the site's records for a provider.
    /// </summary>
    /// <param name="providerName">The provider.</param>
    /// <param name="kind">The kind of mapping.</param>
    /// <param name="localId">The site's record.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The mapping, or <see langword="null"/>.</returns>
    public async Task<AccountingMapping> FindAsync(string providerName, string kind, string localId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(providerName) || string.IsNullOrEmpty(kind) || string.IsNullOrEmpty(localId))
        {
            return null;
        }

        var mapping = await Session.Query<AccountingMapping, AccountingMappingIndex>(
            index => index.ProviderName == providerName && index.Kind == kind && index.LocalId == localId,
            collection: CollectionName)
            .FirstOrDefaultAsync(cancellationToken);

        return mapping is null ? null : await LoadedAsync(mapping);
    }

    /// <summary>
    /// Returns a page of the mappings, by kind and the site's record.
    /// </summary>
    /// <param name="kind">The kind of mapping, or <see langword="null"/> for every kind.</param>
    /// <param name="search">A text the ids or names contain.</param>
    /// <param name="skip">How many mappings to skip.</param>
    /// <param name="take">How many mappings to return.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many mappings match, and the page.</returns>
    public async Task<(int Count, IReadOnlyList<AccountingMapping> Mappings)> PageAsync(string kind, string search, int skip, int take, CancellationToken cancellationToken = default)
    {
        var query = Session.Query<AccountingMapping, AccountingMappingIndex>(collection: CollectionName);

        if (!string.IsNullOrEmpty(kind))
        {
            query = query.Where(index => index.Kind == kind);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var text = search.Trim();

            query = query.Where(index => index.LocalId.Contains(text) || index.ExternalId.Contains(text));
        }

        var count = await query.CountAsync(cancellationToken);
        var mappings = await query.OrderBy(index => index.Kind).ThenBy(index => index.LocalId).Skip(skip).Take(take).ListAsync(cancellationToken);

        return (count, await LoadedAsync(mappings));
    }

    /// <summary>
    /// Returns whether another mapping links the same record of the site for the provider.
    /// </summary>
    /// <param name="mapping">The mapping being saved.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the record is mapped already.</returns>
    public async Task<bool> IsTakenAsync(AccountingMapping mapping, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mapping);

        return await Session.QueryIndex<AccountingMappingIndex>(
            index => index.ProviderName == mapping.ProviderName && index.Kind == mapping.Kind && index.LocalId == mapping.LocalId && index.ItemId != mapping.ItemId,
            collection: CollectionName)
            .CountAsync(cancellationToken) > 0;
    }
}
