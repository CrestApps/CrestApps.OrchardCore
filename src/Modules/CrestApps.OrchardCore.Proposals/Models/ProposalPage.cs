using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Signatures.Models;

namespace CrestApps.OrchardCore.Proposals.Models;

/// <summary>
/// A proposal as its client finds it: what is signed, and what still waits for them.
/// </summary>
public sealed class ProposalPage
{
    /// <summary>
    /// Where it stands.
    /// </summary>
    public ProposalPageState State { get; set; }

    /// <summary>
    /// The proposal.
    /// </summary>
    public Estimate Estimate { get; set; }

    /// <summary>
    /// The request to sign the proposal.
    /// </summary>
    public SignatureRequest Proposal { get; set; }

    /// <summary>
    /// The request to sign the master agreement, when this client was asked to.
    /// </summary>
    public SignatureRequest Waiver { get; set; }

    /// <summary>
    /// Whether the proposal itself is signed.
    /// </summary>
    public bool IsProposalSigned
        => Proposal?.Status == SignatureRequestStatus.Signed;

    /// <summary>
    /// Whether the master agreement still has to be signed.
    /// </summary>
    public bool NeedsWaiver { get; set; }

    /// <summary>
    /// The version of the master agreement that is published now, or 0.
    /// </summary>
    public int CurrentWaiverVersion { get; set; }

    /// <summary>
    /// The ways to sign that every document left accepts.
    /// </summary>
    public AssentMethod Methods
    {
        get
        {
            var methods = AssentMethod.Typed | AssentMethod.Drawn;

            if (!IsProposalSigned && Proposal is not null)
            {
                methods &= Proposal.Methods;
            }

            return NeedsWaiver && Waiver is not null ? methods & Waiver.Methods : methods;
        }
    }

    /// <summary>
    /// What went wrong with an answer: the field it belongs to, or an empty name, and the message.
    /// </summary>
    public List<KeyValuePair<string, string>> Errors { get; } = [];
}
