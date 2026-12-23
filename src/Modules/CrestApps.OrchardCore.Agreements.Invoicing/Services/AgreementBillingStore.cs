using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Invoicing.Indexes;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using OrchardCore.Modules;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Keeps what was billed of agreements. Of two callers that bill the same agreement at the same time, the second one's
/// transaction fails, with its invoice in it.
/// </summary>
internal sealed class AgreementBillingStore : DocumentCatalog<AgreementBillingRecord, AgreementBillingIndex>
{
    public AgreementBillingStore(ISession session, IClock clock)
        : base(session, clock)
    {
        CollectionName = AgreementsConstants.CollectionName;
    }

    /// <inheritdoc/>
    protected override bool CheckConcurrency => true;

    /// <summary>
    /// Lists the agreements whose billing isn't settled.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The agreements' ids.</returns>
    public async Task<IReadOnlyList<string>> ListOpenAsync(CancellationToken cancellationToken = default)
        => [.. (await Session.QueryIndex<AgreementBillingIndex>(index => !index.IsSettled, collection: CollectionName).ListAsync(cancellationToken)).Select(index => index.ItemId)];

    /// <summary>
    /// Lists the active agreements whose billing hasn't started.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The agreements' ids.</returns>
    public async Task<IReadOnlyList<string>> ListWithoutBillingAsync(CancellationToken cancellationToken = default)
    {
        var active = nameof(AgreementStatus.Active);
        var agreements = await Session.QueryIndex<AgreementIndex>(index => index.Status == active, collection: CollectionName).ListAsync(cancellationToken);
        var known = (await Session.QueryIndex<AgreementBillingIndex>(collection: CollectionName).ListAsync(cancellationToken)).Select(index => index.ItemId).ToHashSet(StringComparer.Ordinal);

        return [.. agreements.Select(index => index.ItemId).Where(id => !known.Contains(id))];
    }
}
