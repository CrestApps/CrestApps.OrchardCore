using CrestApps.OrchardCore.Proposals.Models;
using CrestApps.OrchardCore.Signatures.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Proposals.ViewModels;

/// <summary>
/// The page a client reads and signs a proposal on.
/// </summary>
public class ProposalPageViewModel
{
    /// <summary>
    /// The request of the proposal that is shown.
    /// </summary>
    public string RequestId { get; set; }

    /// <summary>
    /// The request of the master agreement that is shown.
    /// </summary>
    public string WaiverRequestId { get; set; }

    /// <summary>
    /// The signer's full name.
    /// </summary>
    public string SignerName { get; set; }

    /// <summary>
    /// How they sign.
    /// </summary>
    public AssentMethod Method { get; set; }

    /// <summary>
    /// The name typed as a signature.
    /// </summary>
    public string TypedName { get; set; }

    /// <summary>
    /// The drawn signature.
    /// </summary>
    public string DrawnImage { get; set; }

    /// <summary>
    /// Whether they agree to the proposal.
    /// </summary>
    public bool AgreesToProposal { get; set; }

    /// <summary>
    /// Whether they agree to the master agreement.
    /// </summary>
    public bool AgreesToWaiver { get; set; }

    /// <summary>
    /// Why they decline.
    /// </summary>
    public string DeclineReason { get; set; }

    /// <summary>
    /// The token of the link.
    /// </summary>
    [BindNever]
    public string Token { get; set; }

    /// <summary>
    /// The proposal as it stands.
    /// </summary>
    [BindNever]
    public ProposalPage Page { get; set; }
}
