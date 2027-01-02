using CrestApps.OrchardCore.Approvals.Models;

namespace CrestApps.OrchardCore.Approvals.Services;

/// <summary>
/// The delegations that hold today, in the site's time zone, for the approval service and the notices.
/// </summary>
public interface IApprovalDelegationService
{
    /// <summary>
    /// Returns the delegations a person decides for today.
    /// </summary>
    /// <param name="delegateUserId">The delegate's user id.</param>
    /// <param name="type">The approval type, or <see langword="null"/> for any.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The delegations.</returns>
    Task<IReadOnlyList<ApprovalDelegation>> ListForDelegateAsync(string delegateUserId, string type, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the delegations a person handed over that hold today.
    /// </summary>
    /// <param name="delegatorUserId">The delegator's user id.</param>
    /// <param name="type">The approval type, or <see langword="null"/> for any.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The delegations.</returns>
    Task<IReadOnlyList<ApprovalDelegation>> ListForDelegatorAsync(string delegatorUserId, string type, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns why a delegation can't be saved; empty when it can.
    /// </summary>
    /// <param name="delegation">The delegation.</param>
    /// <returns>The errors.</returns>
    IReadOnlyList<string> Validate(ApprovalDelegation delegation);
}
