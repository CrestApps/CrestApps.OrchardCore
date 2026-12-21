using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Services;
using OrchardCore.DataSources;
using YesSql;
using YesSql.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Agreements.Reports;

/// <summary>
/// Limits the agreement data sets to the agreements of the accounts their reader may see (plan 16.2).
/// </summary>
internal static class AgreementReportScope
{
    /// <summary>
    /// Narrows a read of the agreement index to the reader's accounts.
    /// </summary>
    /// <returns>The narrowing, or <see langword="null"/> when the reader may see no agreement.</returns>
    public static async Task<Func<IQueryIndex<AgreementIndex>, IQueryIndex<AgreementIndex>>> RestrictAgreementsAsync(IAgreementAccessService access, DataSourceContext context, CancellationToken cancellationToken)
    {
        if (await access.GetScopeAsync(context?.User, cancellationToken) is not { } scope)
        {
            return null;
        }

        if (scope.All)
        {
            return rows => rows;
        }

        if (scope.AccountIds.Count == 0)
        {
            return null;
        }

        var accountIds = scope.AccountIds.ToArray();

        return rows => rows.Where(index => index.AccountId.IsIn(accountIds));
    }

    /// <summary>
    /// Narrows a read of an index keyed by agreement to the agreements of the reader's accounts.
    /// </summary>
    /// <returns>The ids of the agreements the reader may see, an empty list for none, or <see langword="null"/> for every agreement.</returns>
    public static async Task<IReadOnlyList<string>> GetAgreementIdsAsync(IAgreementAccessService access, ISession session, DataSourceContext context, CancellationToken cancellationToken)
    {
        if (await access.GetScopeAsync(context?.User, cancellationToken) is not { } scope)
        {
            return [];
        }

        if (scope.All)
        {
            return null;
        }

        if (scope.AccountIds.Count == 0)
        {
            return [];
        }

        var accountIds = scope.AccountIds.ToArray();

        return [.. (await session.QueryIndex<AgreementIndex>(index => index.AccountId.IsIn(accountIds), collection: AgreementsConstants.CollectionName)
            .ListAsync(cancellationToken))
            .Select(index => index.ItemId)];
    }
}
