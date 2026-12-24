using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// Makes the proposals that renew agreements.
/// </summary>
public interface IProposalRenewalService
{
    /// <summary>
    /// Makes the draft of a proposal that renews an agreement from the day after its end, with its recurring lines raised
    /// by its uplift. It returns the open one when there is one.
    /// </summary>
    /// <param name="agreementId">The agreement to renew.</param>
    /// <param name="isMadeByPolicy">Whether the site makes it because the agreement says so.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The proposal, or why it couldn't be made.</returns>
    Task<EstimateCommandResult> CreateAsync(string agreementId, bool isMadeByPolicy = false, CancellationToken cancellationToken = default);
}
