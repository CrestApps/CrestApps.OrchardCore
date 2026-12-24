using CrestApps.OrchardCore.PaymentAuthorizations.Core.Indexes;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;

/// <summary>
/// Keeps the charges counted against authorizations.
/// </summary>
public sealed class PaymentAuthorizationUseStore : DocumentCatalog<PaymentAuthorizationUse, PaymentAuthorizationUseIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PaymentAuthorizationUseStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public PaymentAuthorizationUseStore(ISession session)
        : base(session)
    {
        CollectionName = PaymentAuthorizationsConstants.CollectionName;
    }

    /// <summary>
    /// Counts the charges of an authorization in a period.
    /// </summary>
    /// <param name="authorizationId">The authorization.</param>
    /// <param name="from">The first day of the period.</param>
    /// <param name="to">The last day of the period.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>How many charges count.</returns>
    public Task<int> CountAsync(string authorizationId, DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
    {
        var first = from.DayNumber;
        var last = to.DayNumber;

        return Session.QueryIndex<PaymentAuthorizationUseIndex>(
            index => index.AuthorizationId == authorizationId && index.Day >= first && index.Day <= last,
            collection: CollectionName)
            .CountAsync(cancellationToken);
    }

    /// <summary>
    /// Finds a charge by its key.
    /// </summary>
    /// <param name="chargeKey">The key.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The charge, or <see langword="null"/>.</returns>
    public async Task<PaymentAuthorizationUse> FindByKeyAsync(string chargeKey, CancellationToken cancellationToken = default)
        => (await Session.Query<PaymentAuthorizationUse, PaymentAuthorizationUseIndex>(index => index.ChargeKey == chargeKey, collection: CollectionName)
            .ListAsync(cancellationToken))

            // Some databases ignore the case of a text; two keys that differ in case are two charges.
            .FirstOrDefault(use => string.Equals(use.ChargeKey, chargeKey, StringComparison.Ordinal));

    /// <summary>
    /// Lists the charges of an authorization, the newest first.
    /// </summary>
    /// <param name="authorizationId">The authorization.</param>
    /// <param name="take">The most to return.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The charges.</returns>
    public async Task<IReadOnlyList<PaymentAuthorizationUse>> ListAsync(string authorizationId, int take, CancellationToken cancellationToken = default)
        => [.. await Session.Query<PaymentAuthorizationUse, PaymentAuthorizationUseIndex>(index => index.AuthorizationId == authorizationId, collection: CollectionName)
            .OrderByDescending(index => index.Day)
            .Take(take)
            .ListAsync(cancellationToken)];

    /// <summary>
    /// Deletes every charge of an authorization, in the caller's unit of work.
    /// </summary>
    /// <param name="authorizationId">The authorization.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>How many were deleted.</returns>
    public async Task<int> DeleteForAuthorizationAsync(string authorizationId, CancellationToken cancellationToken = default)
    {
        var count = 0;

        foreach (var use in await Session.Query<PaymentAuthorizationUse, PaymentAuthorizationUseIndex>(index => index.AuthorizationId == authorizationId, collection: CollectionName).ListAsync(cancellationToken))
        {
            Session.Delete(use, CollectionName);
            count++;
        }

        return count;
    }
}
