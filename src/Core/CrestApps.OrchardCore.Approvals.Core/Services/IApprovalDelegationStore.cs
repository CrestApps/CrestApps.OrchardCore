using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;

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
