namespace CrestApps.OrchardCore.Proposals.ViewModels;

/// <summary>
/// The renewal proposal of an agreement, in its editor.
/// </summary>
public class AgreementRenewalProposalViewModel
{
    /// <summary>
    /// The agreement.
    /// </summary>
    public string AgreementId { get; set; }

    /// <summary>
    /// Whether the agreement renews by a proposal by itself.
    /// </summary>
    public bool RenewsByProposal { get; set; }

    /// <summary>
    /// The open renewal proposal.
    /// </summary>
    public string EstimateId { get; set; }

    /// <summary>
    /// Its number, when it was sent.
    /// </summary>
    public string EstimateNumber { get; set; }

    /// <summary>
    /// Whether the user may make one.
    /// </summary>
    public bool CanCreate { get; set; }
}
