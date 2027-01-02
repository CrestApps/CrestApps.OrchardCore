using CrestApps.OrchardCore.AccountingSync.Core.Indexes;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.WorkQueues;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.AccountingSync.Core.Services;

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
