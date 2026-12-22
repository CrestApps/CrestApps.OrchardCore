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
    /// Converts the signed proposals whose next try is due.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>How many were finished.</returns>
    Task<int> ConvertDueAsync(CancellationToken cancellationToken = default);
}
