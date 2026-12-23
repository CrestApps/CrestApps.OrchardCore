using System.Globalization;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Waivers.Models;

namespace CrestApps.OrchardCore.Waivers.Core.Services;

/// <summary>
/// A person's waiver signatures in a personal data request: the ones they gave and the ones given for them. An export
/// lists each signature with its evidence; an erasure keeps the record that a document was signed (which version, when, by whom to the
/// person) and the SHA-256 of the text, and removes the names, the typed name, the drawing and the browser and address of
/// its evidence. A waiver signed through a signing link also has its signature request, which Signatures keeps whole.
/// </summary>
internal sealed class WaiverPersonalDataContributor : IPersonalDataContributor
{
    public const string SignatureKind = "WaiverSignature";

    private readonly WaiverSignatureStore _signatureStore;
    private readonly IAssentEvidenceFactory _evidence;

    public WaiverPersonalDataContributor(
        WaiverSignatureStore signatureStore,
        IAssentEvidenceFactory evidence)
    {
        _signatureStore = signatureStore;
        _evidence = evidence;
    }

    /// <inheritdoc/>
    public async Task ExportAsync(PersonalDataExportContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var signature in await _signatureStore.ListByUserAsync(context.Subject.UserIds, cancellationToken))
        {
            var record = context.Add(SignatureKind, signature.ItemId, signature.SignedForName, signature.SignedUtc);
            record.Fields[nameof(WaiverSignature.DocumentId)] = signature.DocumentId;
            record.Fields[nameof(WaiverSignature.VersionNumber)] = signature.VersionNumber.ToString(CultureInfo.InvariantCulture);
            record.Fields[nameof(WaiverSignature.SignedForName)] = signature.SignedForName;
            record.Fields[nameof(WaiverSignature.SignerName)] = signature.SignerName;
            record.Fields[nameof(WaiverSignature.Relationship)] = signature.Relationship.ToString();
            record.Fields[nameof(WaiverSignature.Method)] = signature.Method.ToString();
            record.Fields[nameof(WaiverSignature.TypedSignature)] = signature.TypedSignature;
            record.Fields[nameof(WaiverSignature.WithdrawnReason)] = signature.WithdrawnReason;

            // The drawing, the browser and the address are the signer's. Someone the waiver was signed for gets the record,
            // not the data of the person who signed it.
            if (IsSigner(context.Subject, signature))
            {
                record.Fields[nameof(WaiverSignature.DrawnSignature)] = signature.DrawnSignature;

                if (signature.Evidence is { } evidence)
                {
                    record.Fields[nameof(AssentEvidence.UserAgent)] = evidence.UserAgent;
                    record.Fields[nameof(AssentEvidence.Address)] = _evidence.RevealAddress(evidence);
                }
            }
        }
    }

    /// <inheritdoc/>
    public async Task AnonymizeAsync(PersonalDataAnonymizeContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var signature in await _signatureStore.ListByUserAsync(context.Subject.UserIds, cancellationToken))
        {
            if (IsSigner(context.Subject, signature))
            {
                signature.SignerUserId = null;
                signature.SignerName = context.ReplaceName(signature.SignerName);
                signature.TypedSignature = null;
                signature.DrawnSignature = null;
                signature.Evidence.Anonymize(signature.SignerName);
            }

            if (signature.SignedFor.Kind == PartyKinds.User && context.Subject.IsUser(signature.SignedFor.Id))
            {
                signature.SignedForName = context.ReplaceName(signature.SignedForName);
            }

            signature.WithdrawnReason = context.Scrub(signature.WithdrawnReason);

            await _signatureStore.UpdateAsync(signature, cancellationToken);
            context.Result.Count(SignatureKind);
        }
    }

    // A person who signs for themself is the signer, also when they signed through a link without being signed in and no
    // signer was recorded.
    private static bool IsSigner(PersonalDataSubject subject, WaiverSignature signature)
        => subject.IsUser(signature.SignerUserId)
            || (string.IsNullOrEmpty(signature.SignerUserId)
                && signature.Relationship == WaiverSignerRelationship.Self
                && signature.SignedFor.Kind == PartyKinds.User
                && subject.IsUser(signature.SignedFor.Id));
}
