using CrestApps.Core;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Waivers.Models;
using CrestApps.OrchardCore.Waivers.Services;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Waivers.SigningLinks;

/// <summary>
/// Records the waiver signature a signing link brings, with the evidence Signatures took, for the person or record the
/// link was sent for and the version it was sent for. When it can't be recorded this throws, so Signatures tries again
/// later; the waiver signature has the request's id, so it is recorded once however often this runs.
/// </summary>
internal sealed class WaiverSigningLinkObserver : ISignatureObserver
{
    private readonly IWaiverSignatureService _signatures;
    private readonly ILogger _logger;

    public WaiverSigningLinkObserver(
        IWaiverSignatureService signatures,
        ILogger<WaiverSigningLinkObserver> logger)
    {
        _signatures = signatures;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task SignedAsync(SignatureRequest request, CancellationToken cancellationToken = default)
    {
        if (request.Owner.Kind != WaiversConstants.DocumentRecordKind || request.Evidence is null)
        {
            return;
        }

        if (!request.TryGet<WaiverSigningLinkMetadata>(out var link) || link is null)
        {
            // Not made by IWaiverSigningLinkService, such as by a workflow: nothing says who the signature is for, and
            // trying again wouldn't tell. The signed request itself is kept.
            _logger.LogWarning(
                "The signature request '{RequestId}' of the waiver '{DocumentId}' was signed, but it does not say who the signature is for, so no waiver signature was recorded. Send waivers with the waiver's own signature request action.",
                request.ItemId.SanitizeLogValue(),
                request.Owner.Id.SanitizeLogValue());

            return;
        }

        var result = await _signatures.SignAsync(new WaiverSignRequest
        {
            DocumentId = link.DocumentId,
            VersionNumber = link.VersionNumber,
            SignedFor = link.SignedFor,
            SignedForName = link.SignedForName,
            SignerUserId = request.Evidence.SignerUserId,
            SignerName = request.Evidence.SignerName,
            Relationship = link.Relationship,
            Evidence = request.Evidence,
            SignatureRequestId = request.ItemId,
        }, cancellationToken);

        if (!result.Succeeded)
        {
            throw new InvalidOperationException($"The waiver signature could not be recorded: {string.Join("; ", result.Errors.Select(error => error.ErrorMessage))}");
        }
    }
}
