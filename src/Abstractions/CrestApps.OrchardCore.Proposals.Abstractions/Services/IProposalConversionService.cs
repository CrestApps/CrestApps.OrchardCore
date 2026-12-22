using CrestApps.OrchardCore.Proposals.Models;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// Turns signed proposals into their agreement and first invoice.
/// </summary>
public interface IProposalConversionService
{
    /// <summary>
    /// Converts a signed proposal, or finishes what an earlier try left. It is safe to call again, from anywhere: what is
    /// there already isn't made again. It does nothing for a proposal that isn't signed. Call it after your own changes are
    /// committed.
    /// </summary>
    /// <param name="estimateId">The ID of the proposal, which is an estimate.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>How far the conversion is.</returns>
    Task<ProposalConversionResult> ConvertAsync(string estimateId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Closes a signed proposal that can't become its agreement, for good: nothing is made of it, the client is told by
    /// e-mail, and the prepayments and the renewal it held are free again. The signature and the signed copy stay. Refused
    /// once anything was made of it. Check first that the user may manage agreements.
    /// </summary>
    /// <param name="estimateId">The ID of the proposal, which is an estimate.</param>
    /// <param name="reason">Why, as the history says and the client is told.</param>
    /// <param name="userId">The user who closes it.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The proposal, with an error when it can't be closed.</returns>
    Task<ProposalConversionResult> CloseAsync(string estimateId, string reason, string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Converts the signed proposals whose next try is due.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>How many were finished.</returns>
    Task<int> ConvertDueAsync(CancellationToken cancellationToken = default);
}
