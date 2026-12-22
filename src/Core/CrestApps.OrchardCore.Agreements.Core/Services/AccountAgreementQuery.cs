using CrestApps.OrchardCore.Agreements.Core.Indexes;
using YesSql;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// The agreements an account's page lists: the account's own, newest number first, filtered in SQL. Shared by the
/// account's Agreements tab and the isolation probes, so a probe tests the filter the page runs.
/// </summary>
public static class AccountAgreementQuery
{
    /// <summary>
    /// Lists the ids of an account's agreements.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    /// <param name="accountId">The account's content item id.</param>
    /// <param name="max">The most ids to return.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The agreement ids.</returns>
    public static async Task<IReadOnlyList<string>> ListIdsAsync(ISession session, string accountId, int max, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        if (string.IsNullOrEmpty(accountId) || max <= 0)
        {
            return [];
        }

        return [.. (await session.QueryIndex<AgreementIndex>(index => index.AccountId == accountId, collection: AgreementsConstants.CollectionName)
            .OrderByDescending(index => index.Number)
            .Take(max)
            .ListAsync(cancellationToken))
            .Select(index => index.ItemId)];
    }
}
