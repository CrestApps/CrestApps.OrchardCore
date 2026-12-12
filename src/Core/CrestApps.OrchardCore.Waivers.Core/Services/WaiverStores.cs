using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Waivers.Core.Indexes;
using CrestApps.OrchardCore.Waivers.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Waivers.Core.Services;

/// <summary>
/// Stores waiver documents.
/// </summary>
public sealed class WaiverDocumentStore : DocumentCatalog<WaiverDocument, WaiverDocumentIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WaiverDocumentStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public WaiverDocumentStore(ISession session)
        : base(session)
    {
        CollectionName = WaiversConstants.CollectionName;
    }

    /// <summary>
    /// Lists the documents in use, by name.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The documents.</returns>
    public async Task<IReadOnlyList<WaiverDocument>> ListActiveAsync(CancellationToken cancellationToken = default)
    {
        var documents = await Session.Query<WaiverDocument, WaiverDocumentIndex>(index => index.IsActive, collection: CollectionName)
            .OrderBy(index => index.Name)
            .ListAsync(cancellationToken);

        return await LoadedAsync(documents);
    }
}

/// <summary>
/// Stores waiver signatures.
/// </summary>
public sealed class WaiverSignatureStore : DocumentCatalog<WaiverSignature, WaiverSignatureIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WaiverSignatureStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public WaiverSignatureStore(ISession session)
        : base(session)
    {
        CollectionName = WaiversConstants.CollectionName;
    }

    /// <summary>
    /// Lists the signatures given for a person, newest first, withdrawn ones included.
    /// </summary>
    /// <param name="party">The person.</param>
    /// <param name="documentIds">The documents to read signatures of, or <see langword="null"/> for every document.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The signatures.</returns>
    public async Task<IReadOnlyList<WaiverSignature>> ListForPartyAsync(PartyRef party, IReadOnlyCollection<string> documentIds = null, CancellationToken cancellationToken = default)
    {
        if (party.IsEmpty)
        {
            return [];
        }

        var query = Session.Query<WaiverSignature, WaiverSignatureIndex>(index => index.PartyKind == party.Kind && index.PartyId == party.Id, collection: CollectionName);

        if (documentIds is { Count: > 0 })
        {
            query = query.Where(index => index.WaiverId.IsIn(documentIds));
        }

        var signatures = await query
            .OrderByDescending(index => index.SignedUtc)
            .ListAsync(cancellationToken);

        return await LoadedAsync(signatures);
    }

    /// <summary>
    /// Lists the signatures a user gave for parties of a kind, newest first.
    /// </summary>
    /// <param name="signerUserId">The signer's user id.</param>
    /// <param name="partyKind">The kind of party the signatures are for.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The signatures.</returns>
    public async Task<IReadOnlyList<WaiverSignature>> ListBySignerAsync(string signerUserId, string partyKind, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(signerUserId))
        {
            return [];
        }

        var signatures = await Session.Query<WaiverSignature, WaiverSignatureIndex>(index => index.SignerUserId == signerUserId && index.PartyKind == partyKind, collection: CollectionName)
            .OrderByDescending(index => index.SignedUtc)
            .ListAsync(cancellationToken);

        return await LoadedAsync(signatures);
    }

    /// <summary>
    /// Lists the signatures users gave, and the ones given for their user party.
    /// </summary>
    /// <param name="userIds">The users' ids.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The signatures, oldest first.</returns>
    public async Task<IReadOnlyList<WaiverSignature>> ListByUserAsync(IEnumerable<string> userIds, CancellationToken cancellationToken = default)
    {
        var ids = userIds?.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray() ?? [];

        if (ids.Length == 0)
        {
            return [];
        }

        var signatures = await Session.Query<WaiverSignature, WaiverSignatureIndex>(
            index => index.SignerUserId.IsIn(ids) || (index.PartyKind == PartyKinds.User && index.PartyId.IsIn(ids)),
            collection: CollectionName)
            .OrderBy(index => index.SignedUtc)
            .ListAsync(cancellationToken);

        return await LoadedAsync(signatures);
    }

    /// <summary>
    /// Gets the ids of the users who signed for a party.
    /// </summary>
    /// <param name="party">The party.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The user ids, without repeats.</returns>
    public async Task<IReadOnlyList<string>> ListSignerUserIdsAsync(PartyRef party, CancellationToken cancellationToken = default)
    {
        if (party.IsEmpty)
        {
            return [];
        }

        var rows = await Session.QueryIndex<WaiverSignatureIndex>(index => index.PartyKind == party.Kind && index.PartyId == party.Id, collection: CollectionName)
            .ListAsync(cancellationToken);

        return rows
            .Select(row => row.SignerUserId)
            .Where(id => !string.IsNullOrEmpty(id))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>
    /// Finds parties of a kind by the name they were signed for by.
    /// </summary>
    /// <param name="partyKind">The kind of party.</param>
    /// <param name="search">The text the name contains, or empty for the first ones.</param>
    /// <param name="count">The most to return.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The parties' ids and names.</returns>
    public async Task<IReadOnlyList<PartyOption>> SearchPartiesAsync(string partyKind, string search, int count, CancellationToken cancellationToken = default)
    {
        var query = Session.QueryIndex<WaiverSignatureIndex>(index => index.PartyKind == partyKind, collection: CollectionName);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var text = search.Trim();
            query = query.Where(index => index.SignedForName.Contains(text));
        }

        var rows = await query
            .OrderByDescending(index => index.SignedUtc)
            .Take(Math.Max(count, 1) * 10)
            .ListAsync(cancellationToken);

        return rows
            .Where(row => !string.IsNullOrEmpty(row.PartyId))
            .DistinctBy(row => row.PartyId, StringComparer.Ordinal)
            .Take(count)
            .Select(row => new PartyOption(row.PartyId, row.SignedForName))
            .ToArray();
    }

    /// <summary>
    /// Gets the names parties of a kind were last signed for by.
    /// </summary>
    /// <param name="partyKind">The kind of party.</param>
    /// <param name="ids">The parties' ids.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The names by id.</returns>
    public async Task<IReadOnlyDictionary<string, string>> GetPartyNamesAsync(string partyKind, IReadOnlyCollection<string> ids, CancellationToken cancellationToken = default)
    {
        if (ids is null || ids.Count == 0)
        {
            return new Dictionary<string, string>();
        }

        var rows = await Session.QueryIndex<WaiverSignatureIndex>(index => index.PartyKind == partyKind && index.PartyId.IsIn(ids), collection: CollectionName)
            .OrderByDescending(index => index.SignedUtc)
            .ListAsync(cancellationToken);

        var names = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var row in rows)
        {
            names.TryAdd(row.PartyId, row.SignedForName);
        }

        return names;
    }

    /// <summary>
    /// Counts the signatures of a document, withdrawn ones included.
    /// </summary>
    /// <param name="documentId">The document's id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many there are.</returns>
    public Task<int> CountForDocumentAsync(string documentId, CancellationToken cancellationToken = default)
        => Session.QueryIndex<WaiverSignatureIndex>(index => index.WaiverId == documentId, collection: CollectionName).CountAsync(cancellationToken);

    /// <summary>
    /// Returns a page of signatures, newest first.
    /// </summary>
    /// <param name="filter">What to list.</param>
    /// <param name="skip">How many to skip.</param>
    /// <param name="take">How many to return.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many match, and the page of them.</returns>
    public async Task<(int Count, IReadOnlyList<WaiverSignature> Items)> PageAsync(WaiverSignatureFilter filter, int skip, int take, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var search = string.IsNullOrWhiteSpace(filter.Search) ? null : filter.Search.Trim();
        IQuery<WaiverSignature> documents = Session.Query<WaiverSignature>(collection: CollectionName);

        if (search is not null)
        {
            // A text can't seek: grouped by document, the database reads the matches and sorts them instead of walking
            // an index of the order looking for the few rows that hold the text.
            documents = documents.NoIndexOptimizations();
        }

        var query = documents.With<WaiverSignatureIndex>();

        if (!string.IsNullOrEmpty(filter.DocumentId))
        {
            query = query.Where(index => index.WaiverId == filter.DocumentId);
        }

        if (!filter.IncludeWithdrawn)
        {
            query = query.Where(index => !index.IsWithdrawn);
        }

        if (search is not null)
        {
            query = query.Where(index => index.SignedForName.Contains(search) || index.SignerName.Contains(search));
        }

        var count = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(index => index.SignedUtc)
            .Skip(skip)
            .Take(take)
            .ListAsync(cancellationToken);

        return (count, await LoadedAsync(items));
    }
}

/// <summary>
/// Which signatures to list.
/// </summary>
public sealed class WaiverSignatureFilter
{
    /// <summary>
    /// Gets or sets the document, or <see langword="null"/> for every document.
    /// </summary>
    public string DocumentId { get; set; }

    /// <summary>
    /// Gets or sets a text the name of the signer or of the person signed for contains.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets whether withdrawn signatures are listed.
    /// </summary>
    public bool IncludeWithdrawn { get; set; }
}
