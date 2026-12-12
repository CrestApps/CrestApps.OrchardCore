using System.Globalization;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.Waivers.Models;

namespace CrestApps.OrchardCore.Waivers.Core.Services;

/// <summary>
/// A person's waiver signatures in a personal data request: the ones they gave and the ones given for them. An export
/// lists each signature; an erasure keeps the record that a document was signed (which version, when, by whom to the
/// person) and removes the names, the typed name and the drawing.
/// </summary>
internal sealed class WaiverPersonalDataContributor : IPersonalDataContributor
{
    public const string SignatureKind = "WaiverSignature";

    private readonly WaiverSignatureStore _signatureStore;

    public WaiverPersonalDataContributor(WaiverSignatureStore signatureStore)
    {
        _signatureStore = signatureStore;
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
        }
    }

    /// <inheritdoc/>
    public async Task AnonymizeAsync(PersonalDataAnonymizeContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var signature in await _signatureStore.ListByUserAsync(context.Subject.UserIds, cancellationToken))
        {
            if (context.Subject.IsUser(signature.SignerUserId))
            {
                signature.SignerUserId = null;
                signature.SignerName = context.ReplaceName(signature.SignerName);
                signature.TypedSignature = null;
                signature.DrawnSignature = null;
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
}
