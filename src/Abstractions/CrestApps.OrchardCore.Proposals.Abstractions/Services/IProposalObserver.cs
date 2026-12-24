using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Proposals.Models;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// Is told of signed proposals. Implementations may be told more than once of the same one, so what they do must be safe to
/// repeat.
/// </summary>
public interface IProposalObserver
{
    /// <summary>
    /// A signed proposal became its agreement and first invoice.
    /// </summary>
    /// <param name="estimate">The proposal.</param>
    /// <param name="conversion">What it became.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task ConvertedAsync(Estimate estimate, ProposalConversion conversion, CancellationToken cancellationToken = default);
}
