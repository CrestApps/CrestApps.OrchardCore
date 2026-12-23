namespace CrestApps.OrchardCore.Proposals.Models;

/// <summary>
/// The settings of proposals.
/// </summary>
public sealed class ProposalSettings
{
    /// <summary>
    /// The waiver document each client signs with their first proposal, such as a master service agreement, and again when
    /// a new version of it asks for it. Empty means none.
    /// </summary>
    public string MasterAgreementDocumentId { get; set; }

    /// <summary>
    /// Whether renewal proposals are sent as soon as they are made. Otherwise they wait as drafts for a person to check.
    /// </summary>
    public bool SendRenewalProposals { get; set; }
}
