using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// Works out the margin and the discount of an estimate: what the lines in the offer bring in against what
/// they cost, and how much the discounts take off their list price, and whether either crosses the thresholds of
/// <see cref="EstimateApprovalSettings"/>, so the estimate needs approval before it is sent. The result holds costs:
/// show it only to people who may see costs.
/// </summary>
public interface IEstimateMarginService
{
    /// <summary>
    /// Works out the margin of an estimate whose amounts are calculated.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The margin, the discount and whether approval is needed.</returns>
    Task<EstimateMargin> ComputeAsync(Estimate estimate, CancellationToken cancellationToken = default);
}
