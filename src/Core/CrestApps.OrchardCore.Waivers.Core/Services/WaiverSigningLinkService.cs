using System.ComponentModel.DataAnnotations;
using System.Globalization;
using CrestApps.Core;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Waivers.Models;
using CrestApps.OrchardCore.Waivers.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Waivers.Core.Services;

/// <summary>
/// Sends waivers as signing links through Signatures, and keeps on each request what its signature is recorded as.
/// </summary>
internal sealed class WaiverSigningLinkService : IWaiverSigningLinkService
{
    private readonly WaiverDocumentStore _documentStore;
    private readonly ISignatureRequestService _requests;
    private readonly IPartyDirectory _parties;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public WaiverSigningLinkService(
        WaiverDocumentStore documentStore,
        ISignatureRequestService requests,
        IPartyDirectory parties,
        IClock clock,
        IStringLocalizer<WaiverSigningLinkService> stringLocalizer)
    {
        _documentStore = documentStore;
        _requests = requests;
        _parties = parties;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<SignatureRequestResult> CreateAsync(WaiverSigningLinkCreate link, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(link);

        var refused = new SignatureRequestResult();
        var document = string.IsNullOrWhiteSpace(link.DocumentId) ? null : await _documentStore.FindByIdAsync(link.DocumentId, cancellationToken);

        if (document is null || !document.CanBeSigned())
        {
            return refused.Fail(S["This document can't be signed now."]);
        }

        if (link.SignedFor.IsEmpty)
        {
            refused.Fail(S["Choose who the signature is for."]);
        }

        if (!Enum.IsDefined(link.Relationship))
        {
            refused.Fail(S["Choose who the signer is to them."]);
        }
        else if (link.Relationship != WaiverSignerRelationship.Self && !document.AllowSigningOnBehalf)
        {
            refused.Fail(S["Each person signs this waiver for themself."]);
        }

        if (refused.Errors.Count > 0)
        {
            return refused;
        }

        var version = document.GetCurrentVersion();
        var self = link.Relationship == WaiverSignerRelationship.Self;
        var signerName = link.SignerName?.Trim();
        var methods = AssentMethod.None;

        if (document.SignatureMethods.HasFlag(WaiverSignatureMethods.Typed))
        {
            methods |= AssentMethod.Typed;
        }

        if (document.SignatureMethods.HasFlag(WaiverSignatureMethods.Drawn))
        {
            methods |= AssentMethod.Drawn;
        }

        if (document.SignatureMethods.HasFlag(WaiverSignatureMethods.Click))
        {
            methods |= AssentMethod.Click;
        }

        var metadata = new WaiverSigningLinkMetadata
        {
            DocumentId = document.ItemId,
            VersionNumber = version.Number,
            SignedFor = link.SignedFor,
            SignedForName = self ? signerName : await _parties.GetNameAsync(link.SignedFor, cancellationToken) ?? signerName,
            Relationship = link.Relationship,
        };

        return await _requests.CreateAsync(new SignatureRequestCreate
        {
            Owner = new RecordRef(WaiversConstants.DocumentRecordKind, document.ItemId),
            DocumentTitle = document.Name,
            DocumentVersion = version.Number.ToString(CultureInfo.InvariantCulture),
            DocumentText = version.Body,
            DocumentIsHtml = true,
            Signer = new SignatureSigner
            {
                Name = signerName,
                Email = link.SignerEmail,
                Party = self ? link.SignedFor : default,
            },
            Methods = methods == AssentMethod.None ? AssentMethod.Typed : methods,
            Message = link.Message,
            Lifetime = link.Lifetime,
            RequestedByUserId = link.RequestedByUserId,
            RequestedByName = link.RequestedByName,
            SendEmail = link.SendEmail,
            Initialize = request => request.Put(metadata),
        }, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<SignatureRequest>> ListBlockingAsync(string documentId, CancellationToken cancellationToken = default)
        => [.. (await ListAsync(documentId, cancellationToken)).Where(request => request.GetStatus(_clock.UtcNow) is SignatureRequestStatus.Pending or SignatureRequestStatus.Signed)];

    /// <inheritdoc/>
    public async Task<int> RevokeOpenAsync(string documentId, string userId, string reason, CancellationToken cancellationToken = default)
    {
        var revoked = 0;

        foreach (var request in await ListAsync(documentId, cancellationToken))
        {
            if (request.GetStatus(_clock.UtcNow) is SignatureRequestStatus.Pending or SignatureRequestStatus.Expired
                && (await _requests.RevokeAsync(request.ItemId, userId, reason, cancellationToken)).Succeeded)
            {
                revoked++;
            }
        }

        return revoked;
    }

    private async Task<IReadOnlyList<SignatureRequest>> ListAsync(string documentId, CancellationToken cancellationToken)
        => string.IsNullOrWhiteSpace(documentId)
            ? []
            : await _requests.ListForOwnerAsync(new RecordRef(WaiversConstants.DocumentRecordKind, documentId), cancellationToken);
}
