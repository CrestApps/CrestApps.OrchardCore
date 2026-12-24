using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Proposals.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Signatures.Core.Services;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Waivers.Services;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// Checks the signatures of a proposal.
/// </summary>
internal static class ProposalSignatures
{
    public static RecordRef OwnerOf(string estimateId)
        => new(InvoicingConstants.EstimateReferenceType, estimateId);

    /// <summary>
    /// The party the master agreement is signed for.
    /// </summary>
    public static PartyRef ClientOf(Estimate estimate)
        => estimate.BillTo?.Party ?? default;

    /// <summary>
    /// Finds the request the client signed the proposal with. Only this tells whether it is signed: the acceptance and the
    /// conversion follow the signature, and after a crash in between neither is there yet.
    /// </summary>
    public static async Task<SignatureRequest> FindSignedAsync(Estimate estimate, ISignatureRequestService requests, CancellationToken cancellationToken)
        => await requests.FindAsync(estimate.GetProposalSigning()?.RequestId, cancellationToken) is { Status: SignatureRequestStatus.Signed } request
            ? request

            // Signed on a request whose ID was never kept here.
            : (await requests.ListForOwnerAsync(OwnerOf(estimate.ItemId), cancellationToken)).FirstOrDefault(candidate => candidate.Status == SignatureRequestStatus.Signed);

    /// <summary>
    /// Whether a signed request is the signature of exactly this offer: the text it kept is the text that was signed, that
    /// text names the fingerprint, and the values the agreement and the invoice are made from still give that fingerprint.
    /// </summary>
    public static bool IsSignatureOf(SignatureRequest request, Estimate estimate, ProposalOffer offer)
        => request is { Status: SignatureRequestStatus.Signed, Evidence: not null }
            && request.Owner == OwnerOf(estimate.ItemId)
            && !string.IsNullOrEmpty(offer?.Fingerprint)
            && !string.IsNullOrEmpty(request.DocumentText)
            && AssentHashing.Matches(request.DocumentText, request.DocumentSha256)
            && string.Equals(request.Evidence.DocumentSha256, request.DocumentSha256, StringComparison.OrdinalIgnoreCase)
            && request.DocumentText.Contains(offer.Fingerprint, StringComparison.OrdinalIgnoreCase)
            && ProposalFingerprint.Matches(estimate, offer);

    /// <summary>
    /// Whether the master agreement is out of the way: it wasn't asked for, this client signed it before, or they signed it
    /// with this proposal. What they signed with it counts even when a newer version was published since.
    /// </summary>
    public static async Task<bool> HasWaiverAsync(Estimate estimate, ProposalOffer offer, SignatureRequest waiver, IWaiverComplianceService compliance, CancellationToken cancellationToken)
        => string.IsNullOrEmpty(offer.WaiverDocumentId)
            || waiver?.Status == SignatureRequestStatus.Signed
            || await compliance.HasSignedAsync(ClientOf(estimate), [offer.WaiverDocumentId], cancellationToken);
}
