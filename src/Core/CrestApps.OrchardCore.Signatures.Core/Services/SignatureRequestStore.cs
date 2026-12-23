using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Signatures.Core.Indexes;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Signatures.Core.Services;

/// <summary>
/// Stores signature requests.
/// </summary>
public sealed class SignatureRequestStore : DocumentCatalog<SignatureRequest, SignatureRequestIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SignatureRequestStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public SignatureRequestStore(ISession session)
        : base(session)
    {
        CollectionName = SignaturesConstants.CollectionName;
    }

    /// <summary>
    /// Gets a value indicating whether an update fails when another request changed the record meanwhile: always, so a
    /// late write never replaces a signature.
    /// </summary>
    protected override bool CheckConcurrency => true;

    /// <summary>
    /// Reads a request again from the database, so a change another request committed since it was loaded is seen.
    /// </summary>
    /// <param name="requestId">The request's id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The request, or <see langword="null"/>.</returns>
    public async Task<SignatureRequest> FindFreshAsync(string requestId, CancellationToken cancellationToken = default)
    {
        var request = await FindByIdAsync(requestId, cancellationToken);

        if (request is null)
        {
            return null;
        }

        Session.Detach(request, CollectionName);

        return await FindByIdAsync(requestId, cancellationToken);
    }

    /// <summary>
    /// Lists the requests of a record, newest first.
    /// </summary>
    /// <param name="owner">The record.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The requests.</returns>
    public async Task<IReadOnlyList<SignatureRequest>> ListForOwnerAsync(RecordRef owner, CancellationToken cancellationToken = default)
    {
        if (owner.IsEmpty)
        {
            return [];
        }

        var requests = await Session.Query<SignatureRequest, SignatureRequestIndex>(index => index.OwnerKind == owner.Kind && index.OwnerId == owner.Id, collection: CollectionName)
            .OrderByDescending(index => index.CreatedUtc)
            .ListAsync(cancellationToken);

        return await LoadedAsync(requests);
    }

    /// <summary>
    /// Returns the requests of a person: those sent to any of the given e-mail addresses, those made for or signed by any
    /// of the given users, and those someone was asked to sign as or for any of the given parties.
    /// </summary>
    /// <param name="emails">The person's addresses.</param>
    /// <param name="userIds">The ids of the person's users.</param>
    /// <param name="parties">The records that are the person, such as their contact. Someone else may have signed for them.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The requests.</returns>
    public async Task<IReadOnlyList<SignatureRequest>> ListBySignerAsync(IEnumerable<string> emails, IEnumerable<string> userIds, IEnumerable<PartyRef> parties, CancellationToken cancellationToken = default)
    {
        var normalized = emails?
            .Where(email => !string.IsNullOrWhiteSpace(email))
            .Select(email => email.Trim().ToLowerInvariant())
            .Distinct(StringComparer.Ordinal)
            .ToArray() ?? [];
        var users = userIds?
            .Where(userId => !string.IsNullOrWhiteSpace(userId))
            .Select(userId => SignaturesIndexSchema.Fit(userId, SignaturesIndexSchema.IdLength))
            .Distinct(StringComparer.Ordinal)
            .ToArray() ?? [];

        // One query each: every column has its own index, which one condition over them all can't use.
        var found = new Dictionary<string, SignatureRequest>(StringComparer.Ordinal);

        if (normalized.Length > 0)
        {
            foreach (var request in await Session.Query<SignatureRequest, SignatureRequestIndex>(index => index.SignerEmail.IsIn(normalized), collection: CollectionName).ListAsync(cancellationToken))
            {
                found.TryAdd(request.ItemId, request);
            }
        }

        if (users.Length > 0)
        {
            foreach (var request in await Session.Query<SignatureRequest, SignatureRequestIndex>(index => index.SignerUserId.IsIn(users), collection: CollectionName).ListAsync(cancellationToken))
            {
                found.TryAdd(request.ItemId, request);
            }
        }

        foreach (var kind in (parties ?? []).Where(party => !party.IsEmpty).GroupBy(party => party.Kind, StringComparer.Ordinal))
        {
            var partyKind = SignaturesIndexSchema.Fit(kind.Key, SignaturesIndexSchema.KindLength);
            var partyIds = kind.Select(party => SignaturesIndexSchema.Fit(party.Id, SignaturesIndexSchema.IdLength)).Distinct(StringComparer.Ordinal).ToArray();

            foreach (var request in await Session.Query<SignatureRequest, SignatureRequestIndex>(index => index.SignerPartyKind == partyKind && index.SignerPartyId.IsIn(partyIds), collection: CollectionName).ListAsync(cancellationToken))
            {
                found.TryAdd(request.ItemId, request);
            }
        }

        return await LoadedAsync(found.Values);
    }

    /// <summary>
    /// Returns a page of requests, newest first.
    /// </summary>
    /// <param name="filter">What to list.</param>
    /// <param name="utcNow">The time, which decides whether a pending request expired.</param>
    /// <param name="skip">How many to skip.</param>
    /// <param name="take">How many to return.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many match, and the page of them.</returns>
    public async Task<(int Count, IReadOnlyList<SignatureRequest> Items)> PageAsync(SignatureRequestFilter filter, DateTime utcNow, int skip, int take, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var search = string.IsNullOrWhiteSpace(filter.Search) ? null : filter.Search.Trim();
        IQuery<SignatureRequest> documents = Session.Query<SignatureRequest>(collection: CollectionName);

        if (search is not null)
        {
            // A text can't seek: grouped by document, the database reads the matches and sorts them instead of walking
            // an index of the order looking for the few rows that hold the text.
            documents = documents.NoIndexOptimizations();
        }

        var query = documents.With<SignatureRequestIndex>();
        var pending = (int)SignatureRequestStatus.Pending;

        if (filter.Status is { } status)
        {
            var stored = (int)status;

            query = status switch
            {
                // A pending request past its expiry is expired: nothing closes it.
                SignatureRequestStatus.Pending => query.Where(index => index.Status == pending && index.ExpiresUtc > utcNow),
                SignatureRequestStatus.Expired => query.Where(index => index.Status == stored || (index.Status == pending && index.ExpiresUtc <= utcNow)),
                _ => query.Where(index => index.Status == stored),
            };
        }

        if (!string.IsNullOrEmpty(filter.OwnerKind))
        {
            query = query.Where(index => index.OwnerKind == filter.OwnerKind);
        }

        if (search is not null)
        {
            query = query.Where(index => index.SignerName.Contains(search) || index.SignerEmail.Contains(search) || index.DocumentTitle.Contains(search));
        }

        var count = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(index => index.CreatedUtc)
            .Skip(skip)
            .Take(take)
            .ListAsync(cancellationToken);

        return (count, await LoadedAsync(items));
    }
}

/// <summary>
/// Which signature requests to list.
/// </summary>
public sealed class SignatureRequestFilter
{
    /// <summary>
    /// Gets or sets the status, or <see langword="null"/> for every status.
    /// </summary>
    public SignatureRequestStatus? Status { get; set; }

    /// <summary>
    /// Gets or sets the kind of record, or <see langword="null"/> for every kind.
    /// </summary>
    public string OwnerKind { get; set; }

    /// <summary>
    /// Gets or sets a text the signer's name or e-mail address or the document's title contains.
    /// </summary>
    public string Search { get; set; }
}
