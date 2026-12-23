namespace CrestApps.OrchardCore.Proposals.Models;

/// <summary>
/// What happens to the agreement of a proposal when its term ends.
/// </summary>
public enum ProposalRenewal
{
    /// <summary>
    /// The agreement ends.
    /// </summary>
    None = 0,

    /// <summary>
    /// The agreement renews by itself.
    /// </summary>
    Automatic = 1,

    /// <summary>
    /// The client is sent a renewal proposal, and signing it renews the agreement.
    /// </summary>
    ByProposal = 2,
}
