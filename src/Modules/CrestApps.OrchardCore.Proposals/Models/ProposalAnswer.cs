using CrestApps.OrchardCore.Signatures.Models;

namespace CrestApps.OrchardCore.Proposals.Models;

/// <summary>
/// The signature a client gives on the page of a proposal, for every document that waits for one.
/// </summary>
public sealed class ProposalAnswer
{
    /// <summary>
    /// The request of the proposal the client read.
    /// </summary>
    public string RequestId { get; set; }

    /// <summary>
    /// The request of the master agreement the client read.
    /// </summary>
    public string WaiverRequestId { get; set; }

    /// <summary>
    /// How they sign.
    /// </summary>
    public AssentMethod Method { get; set; }

    /// <summary>
    /// The name they sign with.
    /// </summary>
    public string SignerName { get; set; }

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
    /// The visitor's address.
    /// </summary>
    public string RemoteAddress { get; set; }

    /// <summary>
    /// The visitor's browser.
    /// </summary>
    public string UserAgent { get; set; }
}
