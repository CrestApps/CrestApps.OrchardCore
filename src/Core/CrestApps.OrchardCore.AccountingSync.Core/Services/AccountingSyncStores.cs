using CrestApps.OrchardCore.AccountingSync.Core.Indexes;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.WorkQueues;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;
using YesSql.Services;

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

/// <summary>
/// Reads the sync log in the <c>AccountingSyncLog</c> collection. Entries are written through the leased work queue.
/// </summary>
public sealed class AccountingSyncEntryStore : DocumentCatalog<AccountingSyncEntry, AccountingSyncEntryIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AccountingSyncEntryStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public AccountingSyncEntryStore(ISession session)
        : base(session)
    {
        CollectionName = AccountingSyncConstants.LogCollectionName;
    }

    /// <summary>
    /// Finds the entry with a key.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The entry, or <see langword="null"/>.</returns>
    public async Task<AccountingSyncEntry> FindByKeyAsync(string key, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(key))
        {
            return null;
        }

        var entry = await Session.Query<AccountingSyncEntry, AccountingSyncEntryIndex>(index => index.Key == key, collection: CollectionName)
            .FirstOrDefaultAsync(cancellationToken);

        return entry is null ? null : await LoadedAsync(entry);
    }

    /// <summary>
    /// Tells which of the keys have an entry.
    /// </summary>
    /// <param name="keys">The keys.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The keys that have one.</returns>
    public async Task<IReadOnlySet<string>> ListExistingKeysAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(keys);

        if (keys.Count == 0)
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        var entries = await Session.QueryIndex<AccountingSyncEntryIndex>(index => index.Key.IsIn(keys), collection: CollectionName).ListAsync(cancellationToken);

        return entries.Select(index => index.Key).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// Finds the completed export of a document that the accounting package knows by an id.
    /// </summary>
    /// <param name="providerName">The provider.</param>
    /// <param name="kind">The kind of the document.</param>
    /// <param name="externalId">The document's id at the accounting package.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The entry, or <see langword="null"/>.</returns>
    public async Task<AccountingSyncEntry> FindExportByExternalIdAsync(string providerName, string kind, string externalId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(externalId))
        {
            return null;
        }

        var entry = await Session.Query<AccountingSyncEntry, AccountingSyncEntryIndex>(
            index => index.ProviderName == providerName && index.Kind == kind && index.ExternalId == externalId && index.Status == LeasedWorkItemStatus.Completed,
            collection: CollectionName)
            .FirstOrDefaultAsync(cancellationToken);

        return entry is null ? null : await LoadedAsync(entry);
    }

    /// <summary>
    /// Lists the site's invoices that earlier checks of a payment found it recorded on.
    /// </summary>
    /// <param name="providerName">The provider.</param>
    /// <param name="paymentId">The payment's id at the accounting package.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The ids of the invoices.</returns>
    public async Task<IReadOnlyCollection<string>> ListInvoiceIdsOfPaymentAsync(string providerName, string paymentId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(paymentId))
        {
            return [];
        }

        var kind = AccountingSyncConstants.EntryKinds.Payment;

        var checks = await Session.Query<AccountingSyncEntry, AccountingSyncEntryIndex>(
            index => index.ProviderName == providerName && index.Kind == kind && index.ExternalId == paymentId,
            collection: CollectionName)
            .ListAsync(cancellationToken);

        // The check of an invoice's payments may have the same id: a package numbers each kind of record on its own.
        return checks
            .Where(check => string.Equals(check.ExternalKind, AccountingSyncConstants.ChangeKinds.Payment, StringComparison.Ordinal))
            .SelectMany(check => check.InvoiceIds ?? [])
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// Returns a page of the log, newest first.
    /// </summary>
    /// <param name="query">The filter.</param>
    /// <param name="skip">How many entries to skip.</param>
    /// <param name="take">How many entries to return.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many entries match, and the page.</returns>
    public async Task<(int Count, IReadOnlyList<AccountingSyncEntry> Entries)> PageAsync(AccountingSyncLogQuery query, int skip, int take, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var search = Session.Query<AccountingSyncEntry, AccountingSyncEntryIndex>(collection: CollectionName);

        if (query.Status is { } status)
        {
            search = search.Where(index => index.Status == status);
        }

        if (!string.IsNullOrEmpty(query.Kind))
        {
            var kind = query.Kind;

            search = search.Where(index => index.Kind == kind);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var text = query.Search.Trim();

            search = search.Where(index => index.LocalId.Contains(text) || index.ExternalId.Contains(text) || index.Key.Contains(text));
        }

        var count = await search.CountAsync(cancellationToken);
        var entries = await search.OrderByDescending(index => index.CreatedUtc).Skip(skip).Take(take).ListAsync(cancellationToken);

        return (count, await LoadedAsync(entries));
    }
}

/// <summary>
/// The filter of the sync log.
/// </summary>
public sealed class AccountingSyncLogQuery
{
    /// <summary>
    /// Gets or sets the state the entries are in, or <see langword="null"/> for every state.
    /// </summary>
    public LeasedWorkItemStatus? Status { get; set; }

    /// <summary>
    /// Gets or sets the kind of entries, or <see langword="null"/> for every kind.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets a text the key or one of the ids contains.
    /// </summary>
    public string Search { get; set; }
}
