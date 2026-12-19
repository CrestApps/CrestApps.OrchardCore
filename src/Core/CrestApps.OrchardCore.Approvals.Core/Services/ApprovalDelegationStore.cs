using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Core.Indexes;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;

namespace CrestApps.OrchardCore.Approvals.Core.Services;

/// <summary>
/// Stores approval delegations.
/// </summary>
public interface IApprovalDelegationStore : ICatalog<ApprovalDelegation>
{
    /// <summary>
    /// Returns the delegations of a delegator or to a delegate that end on or after a day.
    /// </summary>
    /// <param name="delegatorUserId">The delegator, or <see langword="null"/>.</param>
    /// <param name="delegateUserId">The delegate, or <see langword="null"/>.</param>
    /// <param name="endsOnOrAfter">The earliest last day.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The delegations.</returns>
    Task<IReadOnlyList<ApprovalDelegation>> ListAsync(string delegatorUserId, string delegateUserId, DateOnly endsOnOrAfter, CancellationToken cancellationToken = default);
}

/// <summary>
/// Stores approval delegations in the Approvals collection.
/// </summary>
public sealed class ApprovalDelegationStore : DocumentCatalog<ApprovalDelegation, ApprovalDelegationIndex>, IApprovalDelegationStore
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ApprovalDelegationStore"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    public ApprovalDelegationStore(ISession session)
        : base(session)
    {
        CollectionName = ApprovalsConstants.CollectionName;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ApprovalDelegation>> ListAsync(string delegatorUserId, string delegateUserId, DateOnly endsOnOrAfter, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(delegatorUserId) && string.IsNullOrEmpty(delegateUserId))
        {
            return [];
        }

        var query = string.IsNullOrEmpty(delegatorUserId)
            ? Session.Query<ApprovalDelegation, ApprovalDelegationIndex>(index => index.DelegateUserId == delegateUserId, collection: CollectionName)
            : Session.Query<ApprovalDelegation, ApprovalDelegationIndex>(index => index.DelegatorUserId == delegatorUserId, collection: CollectionName);

        // A person has few delegations; the days and the other party are checked here.
        return [.. (await query.ListAsync(cancellationToken))
            .Where(delegation => delegation.EndsOn >= endsOnOrAfter)
            .Where(delegation => string.IsNullOrEmpty(delegateUserId) || delegation.DelegateUserId == delegateUserId)];
    }
}
