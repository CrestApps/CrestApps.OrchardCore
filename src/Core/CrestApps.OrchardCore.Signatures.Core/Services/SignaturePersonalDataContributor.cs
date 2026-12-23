using System.Globalization;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Signatures.Core.Services;

/// <summary>
/// A person's signature requests in a personal data request, found by the e-mail address they were sent to and by the
/// user they were made for or signed by. An export lists each request and its evidence.
/// </summary>
/// <remarks>
/// An erasure keeps a signed request whole: the text signed, its SHA-256, the evidence of who signed it and the signed
/// copy are the proof of an agreement, which the business may have to show, and the proof is worth nothing once it no
/// longer says who signed. It adds a warning that says how many were kept, so the person who handles the request decides
/// what to do with them. A request that was never signed proves nothing: its text, title, name, e-mail address, user, note
/// and reasons are removed, each <see cref="ISignatureRequestEraser"/> removes what its module put on it, and one that
/// still waits is revoked, so its link can no longer be signed.
/// </remarks>
internal sealed class SignaturePersonalDataContributor : IPersonalDataContributor
{
    public const string RequestKind = SignaturesConstants.RecordKind;

    private readonly SignatureRequestStore _store;
    private readonly IAssentEvidenceFactory _evidence;
    private readonly IEnumerable<ISignatureRequestEraser> _erasers;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public SignaturePersonalDataContributor(
        SignatureRequestStore store,
        IAssentEvidenceFactory evidence,
        IEnumerable<ISignatureRequestEraser> erasers,
        IClock clock,
        IStringLocalizer<SignaturePersonalDataContributor> stringLocalizer)
    {
        _store = store;
        _evidence = evidence;
        _erasers = erasers;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task ExportAsync(PersonalDataExportContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var request in await _store.ListBySignerAsync(context.Subject.Emails, context.Subject.UserIds, context.Subject.Parties, cancellationToken))
        {
            var record = context.Add(RequestKind, request.ItemId, request.DocumentTitle, request.CreatedUtc);
            record.Fields[nameof(SignatureRequest.Status)] = request.GetStatus(_clock.UtcNow).ToString();
            record.Fields[nameof(SignatureSigner.Name)] = request.Signer.Name;
            record.Fields[nameof(SignatureRequest.Message)] = request.Message;
            record.Fields[nameof(SignatureRequest.DeclineReason)] = request.DeclineReason;

            if (request.Evidence is { } evidence)
            {
                record.Fields[nameof(AssentEvidence.SignerName)] = evidence.SignerName;
                record.Fields[nameof(AssentEvidence.SignedUtc)] = evidence.SignedUtc.ToString("O", CultureInfo.InvariantCulture);
                record.Fields[nameof(AssentEvidence.DocumentSha256)] = evidence.DocumentSha256;
            }

            // Someone else can have signed for the person. Their address, browser and drawn signature aren't the person's.
            if (!SignatureRequestSubjects.IsSigner(request, context.Subject))
            {
                continue;
            }

            record.Fields[nameof(SignatureSigner.Email)] = request.Signer.Email;

            if (request.Evidence is { } signature)
            {
                record.Fields[nameof(AssentEvidence.Method)] = signature.Method.ToString();
                record.Fields[nameof(AssentEvidence.TypedName)] = signature.TypedName;
                record.Fields[nameof(AssentEvidence.DrawnImage)] = signature.DrawnImage;
                record.Fields[nameof(AssentEvidence.Address)] = _evidence.RevealAddress(signature);
                record.Fields[nameof(AssentEvidence.UserAgent)] = signature.UserAgent;
            }
        }
    }

    /// <inheritdoc/>
    public async Task AnonymizeAsync(PersonalDataAnonymizeContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var kept = 0;

        foreach (var request in await _store.ListBySignerAsync(context.Subject.Emails, context.Subject.UserIds, context.Subject.Parties, cancellationToken))
        {
            if (request.Status == SignatureRequestStatus.Signed)
            {
                kept++;

                continue;
            }

            if (request.Status == SignatureRequestStatus.Pending)
            {
                // Its link must not be signed once the request no longer says who it is for.
                request.Status = SignatureRequestStatus.Revoked;
                request.ClosedUtc = DateTime.SpecifyKind(_clock.UtcNow, DateTimeKind.Utc);
                request.RevokeReason = S["The signer's personal data was erased."].Value;
            }

            request.Signer = new SignatureSigner
            {
                Name = context.ReplaceName(request.Signer.Name),
            };

            // A text made for one person can name them in every line, so it goes whole, with its SHA-256.
            request.DocumentTitle = S["Erased document"].Value;
            request.DocumentText = null;
            request.DocumentSha256 = null;
            request.Message = null;
            request.DeclineReason = context.Scrub(request.DeclineReason);
            request.RevokeReason = context.Scrub(request.RevokeReason);

            foreach (var eraser in _erasers)
            {
                await eraser.EraseAsync(request, cancellationToken);
            }

            await _store.UpdateAsync(request, cancellationToken);
            context.Result.Count(RequestKind);
        }

        if (kept > 0)
        {
            context.Result.Warnings.Add(S["{0} signed documents were kept with their evidence (who signed, when and how) and their signed copies, because they prove an agreement. Check whether the business still has to keep them.", kept].Value);
        }
    }
}
