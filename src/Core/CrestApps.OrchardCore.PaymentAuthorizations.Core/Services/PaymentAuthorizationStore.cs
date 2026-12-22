using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.Indexes;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;

/// <summary>
/// Keeps payment authorizations. An update fails when someone else changed the authorization since it was read.
/// </summary>
public sealed class PaymentAuthorizationStore : DocumentCatalog<PaymentAuthorization, PaymentAuthorizationIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PaymentAuthorizationStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public PaymentAuthorizationStore(ISession session)
        : base(session)
    {
        CollectionName = PaymentAuthorizationsConstants.CollectionName;
    }

    /// <inheritdoc/>
    protected override bool CheckConcurrency => true;

    /// <summary>
    /// Reads an authorization from the database, also when this session has it already.
    /// </summary>
    /// <param name="authorizationId">The id.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The authorization, or <see langword="null"/>.</returns>
    public async Task<PaymentAuthorization> FindFreshAsync(string authorizationId, CancellationToken cancellationToken = default)
    {
        var authorization = await FindByIdAsync(authorizationId, cancellationToken);

        if (authorization is null)
        {
            return null;
        }

        Forget(authorization);

        return await FindByIdAsync(authorizationId, cancellationToken);
    }

    /// <summary>
    /// Takes an authorization out of the session, so nothing about it is saved.
    /// </summary>
    /// <param name="authorization">The authorization.</param>
    public void Forget(PaymentAuthorization authorization)
        => Session.Detach(authorization, CollectionName);

    /// <summary>
    /// Lists the authorizations of a payer on a rail that are stored as active.
    /// </summary>
    /// <param name="payer">The payer.</param>
    /// <param name="rail">The rail.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The authorizations.</returns>
    public async Task<IReadOnlyList<PaymentAuthorization>> ListActiveAsync(PartyRef payer, string rail, CancellationToken cancellationToken = default)
    {
        var (kind, id) = Fit(payer);
        var railKey = PaymentAuthorizationsIndexSchema.Fit(rail, PaymentAuthorizationsIndexSchema.KindLength);
        var active = (int)PaymentAuthorizationStatus.Active;

        return await LoadedAsync(await Session.Query<PaymentAuthorization, PaymentAuthorizationIndex>(
            index => index.PayerKind == kind && index.PayerId == id && index.Status == active && index.Rail == railKey,
            collection: CollectionName)
            .ListAsync(cancellationToken));
    }

    /// <summary>
    /// Lists the authorizations of a payer, the newest first.
    /// </summary>
    /// <param name="payer">The payer.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The authorizations.</returns>
    public async Task<IReadOnlyList<PaymentAuthorization>> ListForPayerAsync(PartyRef payer, CancellationToken cancellationToken = default)
    {
        var (kind, id) = Fit(payer);

        var found = await Session.Query<PaymentAuthorization, PaymentAuthorizationIndex>(
            index => index.PayerKind == kind && index.PayerId == id,
            collection: CollectionName)
            .OrderByDescending(index => index.CreatedUtc)
            .ListAsync(cancellationToken);

        // Some databases ignore the case of a text, and a long id is cut in the index: only this payer's are returned.
        return await LoadedAsync(found.Where(authorization => PaymentAuthorizationMatcher.IsSameParty(authorization.Payer, payer)));
    }

    /// <summary>
    /// Lists the ids of the active authorizations whose last day is over.
    /// </summary>
    /// <param name="today">Today, in the site's time zone.</param>
    /// <param name="skip">How many to skip.</param>
    /// <param name="take">The most to return.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The ids.</returns>
    public async Task<IReadOnlyList<string>> ListEndedIdsAsync(DateOnly today, int skip, int take, CancellationToken cancellationToken = default)
    {
        var active = (int)PaymentAuthorizationStatus.Active;
        var day = today.DayNumber;
        var rows = await Session.QueryIndex<PaymentAuthorizationIndex>(index => index.Status == active && index.EndDay < day, collection: CollectionName)
            .OrderBy(index => index.EndDay)
            .ThenBy(index => index.ItemId)
            .Skip(skip)
            .Take(take)
            .ListAsync(cancellationToken);

        return [.. rows.Select(row => row.ItemId)];
    }

    /// <summary>
    /// Lists the ids of the authorizations that wait for a signature since before a time, the oldest first.
    /// </summary>
    /// <param name="createdBeforeUtc">The time, in UTC.</param>
    /// <param name="skip">How many to skip.</param>
    /// <param name="take">The most to return.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The ids.</returns>
    public async Task<IReadOnlyList<string>> ListWaitingIdsAsync(DateTime createdBeforeUtc, int skip, int take, CancellationToken cancellationToken = default)
    {
        var pending = (int)PaymentAuthorizationStatus.Pending;
        var rows = await Session.QueryIndex<PaymentAuthorizationIndex>(index => index.Status == pending && index.CreatedUtc < createdBeforeUtc, collection: CollectionName)
            .OrderBy(index => index.CreatedUtc)
            .Skip(skip)
            .Take(take)
            .ListAsync(cancellationToken);

        return [.. rows.Select(row => row.ItemId)];
    }

    /// <summary>
    /// Lists the authorizations a person signed or pays for.
    /// </summary>
    /// <param name="emails">Their e-mail addresses.</param>
    /// <param name="userIds">Their user ids.</param>
    /// <param name="parties">The records that are the person, such as their contact, which can pay while someone else signs.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The authorizations.</returns>
    public async Task<IReadOnlyList<PaymentAuthorization>> ListForPersonAsync(IEnumerable<string> emails, IEnumerable<string> userIds, IEnumerable<PartyRef> parties, CancellationToken cancellationToken = default)
    {
        var addresses = (emails ?? [])
            .Where(email => !string.IsNullOrWhiteSpace(email))
            .Select(email => email.Trim().ToLowerInvariant())
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var users = (userIds ?? [])
            .Where(userId => !string.IsNullOrWhiteSpace(userId))
            .Select(userId => PaymentAuthorizationsIndexSchema.Fit(userId, PaymentAuthorizationsIndexSchema.IdLength))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var found = new Dictionary<string, PaymentAuthorization>(StringComparer.Ordinal);

        // One query each: every column has an index of its own, which one condition over them all can't use.
        if (addresses.Length > 0)
        {
            Add(await Session.Query<PaymentAuthorization, PaymentAuthorizationIndex>(index => index.SignerEmail.IsIn(addresses), collection: CollectionName).ListAsync(cancellationToken));
        }

        if (users.Length > 0)
        {
            var userKind = PartyKinds.User;

            Add(await Session.Query<PaymentAuthorization, PaymentAuthorizationIndex>(index => index.SignerUserId.IsIn(users), collection: CollectionName).ListAsync(cancellationToken));
            Add(await Session.Query<PaymentAuthorization, PaymentAuthorizationIndex>(index => index.PayerKind == userKind && index.PayerId.IsIn(users), collection: CollectionName).ListAsync(cancellationToken));
        }

        foreach (var kind in (parties ?? []).Where(party => !party.IsEmpty).GroupBy(party => party.Kind, StringComparer.Ordinal))
        {
            var payerKind = PaymentAuthorizationsIndexSchema.Fit(kind.Key, PaymentAuthorizationsIndexSchema.KindLength);
            var payerIds = kind.Select(party => PaymentAuthorizationsIndexSchema.Fit(party.Id, PaymentAuthorizationsIndexSchema.IdLength)).Distinct(StringComparer.Ordinal).ToArray();

            Add(await Session.Query<PaymentAuthorization, PaymentAuthorizationIndex>(index => index.PayerKind == payerKind && index.PayerId.IsIn(payerIds), collection: CollectionName).ListAsync(cancellationToken));
        }

        return await LoadedAsync(found.Values);

        void Add(IEnumerable<PaymentAuthorization> authorizations)
        {
            foreach (var authorization in authorizations)
            {
                found.TryAdd(authorization.ItemId, authorization);
            }
        }
    }

    /// <summary>
    /// Lists one page of authorizations, the newest first.
    /// </summary>
    /// <param name="filter">Which authorizations.</param>
    /// <param name="today">Today, in the site's time zone.</param>
    /// <param name="skip">How many to skip.</param>
    /// <param name="take">The size of the page.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>How many match, and the page.</returns>
    public async Task<(int Count, IReadOnlyList<PaymentAuthorization> Items)> PageAsync(PaymentAuthorizationFilter filter, DateOnly today, int skip, int take, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var search = string.IsNullOrWhiteSpace(filter.Search) ? null : filter.Search.Trim();
        IQuery<PaymentAuthorization> documents = Session.Query<PaymentAuthorization>(collection: CollectionName);

        if (search is not null)
        {
            // A text can't seek: grouped by document, the database reads the matches and sorts them instead of walking an
            // index of the order looking for the few rows that hold the text.
            documents = documents.NoIndexOptimizations();
        }

        var query = documents.With<PaymentAuthorizationIndex>();

        if (filter.Status is { } status)
        {
            var stored = (int)status;
            var active = (int)PaymentAuthorizationStatus.Active;
            var day = today.DayNumber;

            query = status switch
            {
                // Past its last day it is expired, also before the background task writes that down.
                PaymentAuthorizationStatus.Active => query.Where(index => index.Status == active && index.EndDay >= day),
                PaymentAuthorizationStatus.Expired => query.Where(index => index.Status == stored || (index.Status == active && index.EndDay < day)),
                _ => query.Where(index => index.Status == stored),
            };
        }

        if (!string.IsNullOrWhiteSpace(filter.Rail))
        {
            var rail = PaymentAuthorizationsIndexSchema.Fit(filter.Rail, PaymentAuthorizationsIndexSchema.KindLength);
            query = query.Where(index => index.Rail == rail);
        }

        if (!filter.Payer.IsEmpty)
        {
            var (kind, id) = Fit(filter.Payer);
            query = query.Where(index => index.PayerKind == kind && index.PayerId == id);
        }

        if (search is not null)
        {
            query = query.Where(index => index.PayerName.Contains(search) || index.SignerName.Contains(search) || index.Last4 == search);
        }

        var count = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(index => index.CreatedUtc).Skip(skip).Take(take).ListAsync(cancellationToken);

        return (count, await LoadedAsync(items));
    }

    private static (string Kind, string Id) Fit(PartyRef party)
        => (PaymentAuthorizationsIndexSchema.Fit(party.Kind, PaymentAuthorizationsIndexSchema.KindLength), PaymentAuthorizationsIndexSchema.Fit(party.Id, PaymentAuthorizationsIndexSchema.IdLength));
}
