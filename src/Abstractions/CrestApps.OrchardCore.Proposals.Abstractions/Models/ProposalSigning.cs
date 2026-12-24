namespace CrestApps.OrchardCore.Proposals.Models;

/// <summary>
/// The signature requests of a sent proposal, kept on the estimate: the proposal's own, and the one of the document that
/// must be signed with it.
/// </summary>
public sealed class ProposalSigning
{
    /// <summary>
    /// The signature request of the proposal.
    /// </summary>
    public string RequestId { get; set; }

    /// <summary>
    /// The signature request of the document signed with it. Empty when the client had signed its current version.
    /// </summary>
    public string WaiverRequestId { get; set; }

    /// <summary>
    /// The version of the document <see cref="WaiverRequestId"/> asks for.
    /// </summary>
    public int WaiverVersion { get; set; }
}
