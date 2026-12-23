using CrestApps.Core;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Proposals.Models;

namespace CrestApps.OrchardCore.Proposals;

/// <summary>
/// Reads the parts of a proposal from its estimate.
/// </summary>
public static class ProposalEstimateExtensions
{
    /// <summary>
    /// The terms staff chose, or <see langword="null"/> when the estimate has none.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    public static ProposalTerms GetProposalTerms(this Estimate estimate)
        => Get<ProposalTerms>(estimate);

    /// <summary>
    /// The frozen offer, or <see langword="null"/> when the estimate wasn't sent as a proposal.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    public static ProposalOffer GetProposalOffer(this Estimate estimate)
        => Get<ProposalOffer>(estimate);

    /// <summary>
    /// The signature requests of the proposal, or <see langword="null"/> when none was made.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    public static ProposalSigning GetProposalSigning(this Estimate estimate)
        => Get<ProposalSigning>(estimate);

    /// <summary>
    /// How far the conversion is, or <see langword="null"/> when the proposal isn't signed.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    public static ProposalConversion GetProposalConversion(this Estimate estimate)
        => Get<ProposalConversion>(estimate);

    private static T Get<T>(Estimate estimate)
        where T : class, new()
    {
        ArgumentNullException.ThrowIfNull(estimate);

        return estimate.TryGet<T>(out var found) ? found : null;
    }
}
