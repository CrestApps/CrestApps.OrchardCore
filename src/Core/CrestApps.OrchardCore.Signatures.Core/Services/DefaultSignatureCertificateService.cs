using System.Security.Cryptography;
using CrestApps.Core;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Attachments.Models;
using CrestApps.OrchardCore.Attachments.Services;
using CrestApps.OrchardCore.BusinessDocuments.Models;
using CrestApps.OrchardCore.BusinessDocuments.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Signatures.Core.Services;

/// <summary>
/// The default <see cref="ISignatureCertificateService"/>: the document signed and a certificate of the evidence, built
/// as a Business Documents document of the <see cref="SignaturesConstants.CertificateDocumentKind"/> kind, rendered by
/// the Business Documents PDF feature and kept as an encrypted attachment of the signature request. The request owns the
/// file, not the record signed: a record's own files can be removed by whoever may edit it, and by the clean-up of files
/// its timeline doesn't list.
/// </summary>
public sealed class DefaultSignatureCertificateService : ISignatureCertificateService
{
    private readonly IAssentEvidenceFactory _evidence;
    private readonly ISiteService _siteService;
    private readonly ILocalClock _localClock;
    private readonly IServiceProvider _services;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultSignatureCertificateService"/> class.
    /// </summary>
    public DefaultSignatureCertificateService(
        IAssentEvidenceFactory evidence,
        ISiteService siteService,
        ILocalClock localClock,
        IServiceProvider services,
        ILogger<DefaultSignatureCertificateService> logger,
        IStringLocalizer<DefaultSignatureCertificateService> stringLocalizer)
    {
        _evidence = evidence;
        _siteService = siteService;
        _localClock = localClock;
        _services = services;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<SignatureCertificate> RenderAsync(SignatureRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await RenderExactAsync(request, cancellationToken) is { Content: { } content }
            ? new SignatureCertificate(GetFileName(request), content)
            : null;
    }

    // A certificate is a proof: it is written with every character of what was signed, or not at all.
    private async Task<BusinessDocumentPdfResult> RenderExactAsync(SignatureRequest request, CancellationToken cancellationToken)
    {
        if (request.Evidence is null || _services.GetService<IBusinessDocumentPdfRenderer>() is not { } renderer)
        {
            return null;
        }

        if (!IsDocumentIntact(request))
        {
            // A certificate says that this is the text that was signed, so it is never made of another text.
            _logger.LogError("The text of the signature request '{RequestId}' no longer matches what was signed; no certificate is made of it.", request.ItemId.SanitizeLogValue());

            return null;
        }

        var document = await BuildAsync(request, cancellationToken);

        return await renderer.RenderExactAsync(document, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<string> StoreAsync(SignatureRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (_services.GetService<IAttachmentService>() is not { } attachments)
        {
            return null;
        }

        var rendered = await RenderExactAsync(request, cancellationToken);

        if (rendered is null)
        {
            return null;
        }

        if (rendered.Content is null)
        {
            var missing = string.Join(' ', rendered.MissingCharacters);

            _logger.LogWarning("The certificate of the signature request '{RequestId}' was not made, because its text can't be written whole ({Problem}: {Characters}).", request.ItemId.SanitizeLogValue(), rendered.Problem, missing.SanitizeLogValue());
            request.CertificateProblem = rendered.Problem;
            request.CertificateMissingCharacters = missing.Length == 0 ? null : missing;

            return null;
        }

        var result = await attachments.AddAsync(
        [
            new AttachmentUpload
            {
                Owner = new RecordRef(SignaturesConstants.RecordKind, request.ItemId),
                FileName = GetFileName(request),
                DeclaredContentType = "application/pdf",
                Content = rendered.Content,
                UploadedBy = string.IsNullOrEmpty(request.Evidence.SignerUserId)
                    ? default
                    : new PartyRef(PartyKinds.User, request.Evidence.SignerUserId),
            },
        ], cancellationToken);

        if (!result.Succeeded || result.Attachments.Count == 0)
        {
            _logger.LogWarning("The certificate of the signature request '{RequestId}' could not be kept: {Errors}", request.ItemId.SanitizeLogValue(), string.Join("; ", result.Errors).SanitizeLogValue());

            return null;
        }

        request.CertificateAttachmentId = result.Attachments[0].ItemId;
        request.CertificateSha256 = Convert.ToHexStringLower(SHA256.HashData(rendered.Content));
        request.CertificateProblem = BusinessDocumentPdfProblem.None;
        request.CertificateMissingCharacters = null;

        return request.CertificateAttachmentId;
    }

    /// <inheritdoc/>
    public async Task<SignatureCertificate> GetAsync(SignatureRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.Evidence is null)
        {
            return null;
        }

        try
        {
            // The file made when the person signed comes first: it stays what it was even when the request was changed
            // since. Without it, or when it is no longer that file, the certificate is rendered again from the evidence.
            return await ReadKeptAsync(request, cancellationToken) is { } kept && IsKeptFile(request, kept)
                ? new SignatureCertificate(GetFileName(request), kept)
                : await RenderAsync(request, cancellationToken);
        }
        catch (Exception ex) when (!ex.IsFatal() && ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "The certificate of the signature request '{RequestId}' could not be read or made.", request.ItemId.SanitizeLogValue());

            return null;
        }
    }

    /// <inheritdoc/>
    public async Task<SignatureIntegrity> VerifyAsync(SignatureRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new SignatureIntegrity
        {
            IsDocumentIntact = IsDocumentIntact(request),
            IsCertificateIntact = string.IsNullOrEmpty(request.CertificateAttachmentId)
                ? null
                : await ReadKeptAsync(request, cancellationToken) is { } kept && IsKeptFile(request, kept),
        };
    }

    /// <summary>
    /// Gets whether the text of a request is still the text it was sent with and, once signed, the text signed.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    internal static bool IsDocumentIntact(SignatureRequest request)
        => request.IsErased() || AssentHashing.Matches(request.DocumentText, request.DocumentSha256)
            && (request.Evidence is null || AssentHashing.Matches(request.DocumentText, request.Evidence.DocumentSha256));

    private static bool IsKeptFile(SignatureRequest request, byte[] content)
        => string.Equals(Convert.ToHexStringLower(SHA256.HashData(content)), request.CertificateSha256, StringComparison.OrdinalIgnoreCase);

    private async Task<byte[]> ReadKeptAsync(SignatureRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(request.CertificateAttachmentId)
            || _services.GetService<IAttachmentService>() is not { } attachments
            || await attachments.FindAsync(request.CertificateAttachmentId, cancellationToken) is not { } attachment)
        {
            return null;
        }

        try
        {
            return await attachments.ReadAsync(attachment, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "The kept certificate of the signature request '{RequestId}' could not be read.", request.ItemId.SanitizeLogValue());

            return null;
        }
    }

    /// <summary>
    /// Builds the certificate of a signed request as a business document.
    /// </summary>
    /// <param name="request">The signed request.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The document.</returns>
    internal async Task<BusinessDocument> BuildAsync(SignatureRequest request, CancellationToken cancellationToken)
    {
        var evidence = request.Evidence;
        var site = await _siteService.GetSiteSettingsAsync();
        var signed = await _localClock.ConvertToLocalAsync(new DateTimeOffset(DateTime.SpecifyKind(evidence.SignedUtc, DateTimeKind.Utc)));
        var zone = await _localClock.GetLocalTimeZoneAsync();
        var signedText = S["{0:f} ({1})", signed.DateTime, zone.TimeZoneId].Value;
        var address = _evidence.RevealAddress(evidence);
        var addressText = address
            ?? (evidence.Address is null ? S["Not kept"].Value : S["Kept as a hash"].Value);
        var method = GetMethodText(evidence.Method);
        var documentText = request.DocumentIsHtml ? CertificateText.FromHtml(request.DocumentText, S, _services.GetService<IBusinessDocumentPdfRenderer>() is { } renderer ? renderer.CanWrite : null) : request.DocumentText?.Trim();

        var document = new BusinessDocument
        {
            Kind = SignaturesConstants.CertificateDocumentKind,
            Title = S["Signed document"],
            Number = request.DocumentTitle,
            Status = new BusinessDocumentStatus(S["Signed"], BusinessDocumentTone.Success),
            Issuer = new BusinessDocumentParty
            {
                Name = site.SiteName,
            },
            RecipientTitle = S["Signed by"],
            Recipient = new BusinessDocumentParty
            {
                Name = evidence.SignerName,
                Email = evidence.SignerEmail,
            },
            Fields =
            [
                new BusinessDocumentField(S["Document"], request.DocumentTitle),
                new BusinessDocumentField(S["Version"], request.DocumentVersion ?? S["Not versioned"].Value),
                new BusinessDocumentField(S["Signed"], signedText),
                new BusinessDocumentField(S["Signed by"], method),
            ],
            Sections =
            [
                new BusinessDocumentSection(request.DocumentTitle, documentText),
                new BusinessDocumentSection(evidence.ConsentTextVersion > 0 ? S["Consent to sign electronically (version {0})", evidence.ConsentTextVersion] : S["Consent to sign electronically"], evidence.ConsentText),
                new BusinessDocumentSection(S["Certificate of signature"], string.Join('\n', new[]
                {
                    S["Signer: {0}", evidence.SignerName].Value,
                    string.Equals(evidence.SignerName, request.Signer.Name, StringComparison.OrdinalIgnoreCase) ? null : S["Sent to: {0}", request.Signer.Name].Value,
                    evidence.SignerEmail is null ? null : S["E-mail: {0}", evidence.SignerEmail].Value,
                    S["Signed: {0}", signedText].Value,
                    S["How: {0}", method].Value,
                    evidence.TypedName is null ? null : S["Typed name: {0}", evidence.TypedName].Value,
                    evidence.Method == AssentMethod.Drawn ? S["Drawn signature: kept with the evidence"].Value : null,
                    S["Document SHA-256: {0}", evidence.DocumentSha256].Value,
                    S["Network address: {0}", addressText].Value,
                    evidence.UserAgent is null ? null : S["Browser: {0}", evidence.UserAgent].Value,
                    evidence.OtherSignedInUserId is null ? null : S["Another account was signed in on that browser"].Value,
                    S["Signature request: {0}", request.ItemId].Value,
                }.Where(line => line is not null))),
            ],
            Footer = S["The SHA-256 above proves the exact text that was signed. Certificate made by {0}.", site.SiteName ?? string.Empty],
        };

        if (!string.IsNullOrEmpty(request.Message))
        {
            document.Sections.Insert(document.Sections.Count - 1, new BusinessDocumentSection(S["Note from the sender (not part of the document signed)"], request.Message));
        }

        if (evidence.Method == AssentMethod.Drawn && DrawnSignatureImage.TryRead(evidence.DrawnImage, out var drawing))
        {
            // Just above the certificate that explains it.
            document.Sections.Insert(document.Sections.Count - 1, new BusinessDocumentSection
            {
                Title = S["Signature of {0}", evidence.SignerName],
                Image = drawing,
                ImageDescription = S["The signature {0} drew", evidence.SignerName],
            });
        }

        if (string.IsNullOrEmpty(evidence.ConsentText))
        {
            // The signer was shown no consent text, so the certificate has no heading for one.
            document.Sections.RemoveAt(1);
        }

        if (_services.GetService<IBusinessDocumentTemplateManager>() is { } templates)
        {
            await templates.ApplyAsync(document, cancellationToken: cancellationToken);
        }

        var context = new SignatureCertificateContext
        {
            Request = request,
            Document = document,
        };

        foreach (var contributor in _services.GetServices<ISignatureCertificateContributor>())
        {
            await contributor.ContributeAsync(context, cancellationToken);
        }

        return document;
    }

    private string GetMethodText(AssentMethod method)
        => method switch
        {
            AssentMethod.Typed => S["Typing their name"],
            AssentMethod.Drawn => S["Drawing their signature"],
            AssentMethod.Click => S["Checking and clicking to agree"],
            AssentMethod.Recorded => S["Agreeing elsewhere, recorded by staff"],
            _ => S["Unknown"],
        };

    private static string GetFileName(SignatureRequest request)
        => $"signed-{request.ItemId}.pdf";
}
