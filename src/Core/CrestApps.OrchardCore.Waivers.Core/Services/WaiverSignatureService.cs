using System.ComponentModel.DataAnnotations;
using CrestApps.Core;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Signatures.Core.Services;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Waivers.Models;
using CrestApps.OrchardCore.Waivers.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Waivers.Core.Services;

/// <summary>
/// Records and withdraws signatures of waiver documents.
/// </summary>
internal sealed class WaiverSignatureService : IWaiverSignatureService
{
    private const int MaxNameLength = 200;

    private readonly WaiverDocumentStore _documentStore;
    private readonly WaiverSignatureStore _signatureStore;
    private readonly IPartyMembershipService _partyMembership;
    private readonly IEnumerable<IWaiverSignatureObserver> _observers;
    private readonly IAssentEvidenceFactory _evidence;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public WaiverSignatureService(
        WaiverDocumentStore documentStore,
        WaiverSignatureStore signatureStore,
        IPartyMembershipService partyMembership,
        IEnumerable<IWaiverSignatureObserver> observers,
        IAssentEvidenceFactory evidence,
        IClock clock,
        ILogger<WaiverSignatureService> logger,
        IStringLocalizer<WaiverSignatureService> stringLocalizer)
    {
        _documentStore = documentStore;
        _signatureStore = signatureStore;
        _partyMembership = partyMembership;
        _observers = observers;
        _evidence = evidence;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<WaiverSignResult> SignAsync(WaiverSignRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!string.IsNullOrEmpty(request.SignatureRequestId)
            && await _signatureStore.FindByIdAsync(request.SignatureRequestId, cancellationToken) is { } recorded)
        {
            return new WaiverSignResult
            {
                Signature = recorded,
            };
        }

        var errors = new List<ValidationResult>();
        var document = string.IsNullOrWhiteSpace(request.DocumentId)
            ? null
            : await _documentStore.FindByIdAsync(request.DocumentId, cancellationToken);

        // A signing link was sent for one version, and the person signed that text: the signature is of that version, even
        // when a newer one was published since (compliance then asks them to sign again, as for anyone), and it is kept
        // even when the waiver was turned off since. It was given, so it is never dropped here.
        var throughLink = request.Evidence is not null;

        if (document is null || (!throughLink && !document.CanBeSigned()))
        {
            errors.Add(new ValidationResult(S["This document can't be signed now."], [nameof(WaiverSignRequest.DocumentId)]));

            return new WaiverSignResult
            {
                Errors = errors,
            };
        }

        var version = throughLink ? document.GetVersion(request.VersionNumber) : document.GetCurrentVersion();

        if (version is null || request.VersionNumber != version.Number)
        {
            errors.Add(new ValidationResult(S["The text changed while you read it. Read the new version, then sign it."], [nameof(WaiverSignRequest.VersionNumber)]));

            return new WaiverSignResult
            {
                Errors = errors,
            };
        }

        if (!throughLink && string.IsNullOrWhiteSpace(request.SignerUserId))
        {
            errors.Add(new ValidationResult(S["Sign in to sign."], [nameof(WaiverSignRequest.SignerUserId)]));
        }

        var signerName = CleanName(request.SignerName);

        if (string.IsNullOrEmpty(signerName) || signerName.Length > MaxNameLength)
        {
            errors.Add(new ValidationResult(S["Enter your full name."], [nameof(WaiverSignRequest.SignerName)]));
        }

        var self = new PartyRef(PartyKinds.User, request.SignerUserId);
        var party = request.SignedFor.IsEmpty && string.IsNullOrEmpty(request.SignedFor.Kind) ? self : request.SignedFor;
        var onBehalf = throughLink ? request.Relationship != WaiverSignerRelationship.Self : party != self;

        if (throughLink && party.IsEmpty)
        {
            errors.Add(new ValidationResult(S["Choose the person the signature is for."], [nameof(WaiverSignRequest.SignedFor)]));
        }

        var signedForName = onBehalf ? CleanName(request.SignedForName) : signerName;
        var relationship = onBehalf ? request.Relationship : WaiverSignerRelationship.Self;

        if (onBehalf)
        {
            if (!throughLink && !document.AllowSigningOnBehalf)
            {
                errors.Add(new ValidationResult(S["Each person signs this document for themself."], [nameof(WaiverSignRequest.SignedFor)]));
            }

            if (relationship == WaiverSignerRelationship.Self || !Enum.IsDefined(relationship))
            {
                errors.Add(new ValidationResult(S["Choose who you are to the person you sign for."], [nameof(WaiverSignRequest.Relationship)]));
            }

            if (string.IsNullOrEmpty(signedForName) || signedForName.Length > MaxNameLength)
            {
                errors.Add(new ValidationResult(S["Enter the full name of the person you sign for."], [nameof(WaiverSignRequest.SignedForName)]));
            }

            if (string.IsNullOrEmpty(party.Kind) || (string.IsNullOrEmpty(party.Id) && party.Kind != WaiversConstants.DependentPartyKind))
            {
                errors.Add(new ValidationResult(S["Choose the person you sign for."], [nameof(WaiverSignRequest.SignedFor)]));
            }
        }

        string typed = null;
        string drawn = null;
        var method = request.Method;

        if (throughLink)
        {
            // Signatures checked the signature on the signing page; the waiver keeps it the way waivers keep one.
            method = request.Evidence.Method switch
            {
                AssentMethod.Drawn => WaiverSignatureMethods.Drawn,
                AssentMethod.Click => WaiverSignatureMethods.Click,
                _ => WaiverSignatureMethods.Typed,
            };
            typed = method == WaiverSignatureMethods.Typed ? CleanName(request.Evidence.TypedName ?? request.Evidence.SignerName) : null;
            drawn = method == WaiverSignatureMethods.Drawn ? request.Evidence.DrawnImage : null;
        }
        else if (request.Method is not (WaiverSignatureMethods.Typed or WaiverSignatureMethods.Drawn or WaiverSignatureMethods.Click) || !document.SignatureMethods.HasFlag(request.Method))
        {
            errors.Add(new ValidationResult(S["Choose a way to sign this document."], [nameof(WaiverSignRequest.Method)]));
        }
        else if (request.Method == WaiverSignatureMethods.Typed)
        {
            typed = CleanName(request.TypedSignature);

            if (string.IsNullOrEmpty(typed) || !string.Equals(typed, signerName, StringComparison.OrdinalIgnoreCase))
            {
                errors.Add(new ValidationResult(S["Type your full name, as you entered it above, to sign."], [nameof(WaiverSignRequest.TypedSignature)]));
            }
        }
        else if (request.Method == WaiverSignatureMethods.Drawn)
        {
            drawn = request.DrawnSignature?.Trim();

            if (!DrawnSignatureImage.IsValid(drawn, WaiversConstants.MaxDrawnSignatureLength))
            {
                errors.Add(new ValidationResult(S["Draw your signature in the box."], [nameof(WaiverSignRequest.DrawnSignature)]));
            }
        }

        if (errors.Count > 0)
        {
            return new WaiverSignResult
            {
                Errors = errors,
            };
        }

        if (party.Kind == WaiversConstants.DependentPartyKind && string.IsNullOrEmpty(party.Id))
        {
            party = new PartyRef(WaiversConstants.DependentPartyKind, UniqueId.GenerateId());
        }

        // The evidence is kept the way every signature is: the SHA-256 of the text signed, the statement agreed to,
        // the browser and the address (Signatures). A signature made through a link already has it.
        var evidence = request.Evidence ?? await CreateEvidenceAsync(request, document, version, self, signerName, method, typed, drawn, cancellationToken);

        var signature = new WaiverSignature
        {
            ItemId = string.IsNullOrEmpty(request.SignatureRequestId) ? UniqueId.GenerateId() : request.SignatureRequestId,
            DocumentId = document.ItemId,
            VersionNumber = version.Number,
            SignedFor = party,
            SignedForName = signedForName,
            SignerUserId = request.SignerUserId,
            SignerName = signerName,
            Relationship = relationship,
            Method = method,
            TypedSignature = typed,
            DrawnSignature = drawn,
            SignedUtc = throughLink ? evidence.SignedUtc : _clock.UtcNow,
            Evidence = evidence,
        };

        await _signatureStore.CreateAsync(signature, cancellationToken);

        foreach (var observer in _observers)
        {
            try
            {
                await observer.SignedAsync(signature, document, cancellationToken);
            }
            catch (Exception ex) when (!ex.IsFatal())
            {
                _logger.LogError(ex, "A waiver signature observer failed for the signature '{SignatureId}'.", signature.ItemId);
            }
        }

        return new WaiverSignResult
        {
            Signature = signature,
        };
    }

    private Task<AssentEvidence> CreateEvidenceAsync(
        WaiverSignRequest request,
        WaiverDocument document,
        WaiverDocumentVersion version,
        PartyRef signer,
        string signerName,
        WaiverSignatureMethods method,
        string typed,
        string drawn,
        CancellationToken cancellationToken)
        => _evidence.CreateAsync(new AssentCapture
        {
            Method = method switch
            {
                WaiverSignatureMethods.Drawn => AssentMethod.Drawn,
                WaiverSignatureMethods.Click => AssentMethod.Click,
                _ => AssentMethod.Typed,
            },
            SignerName = signerName,
            SignerUserId = request.SignerUserId,
            SignerParty = signer,
            DocumentTitle = document.Name,
            DocumentVersion = version.Number.ToString(System.Globalization.CultureInfo.InvariantCulture),
            DocumentText = version.Body,
            ConsentText = S["I have read the text above and I agree to it."],
            ConsentTextVersion = 0,
            TypedName = typed,
            DrawnImage = drawn,
            RemoteAddress = request.RemoteAddress,
            UserAgent = request.UserAgent,
        }, cancellationToken);

    /// <inheritdoc/>
    public async Task<WaiverSignature> WithdrawAsync(string signatureId, string userId, string reason, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(signatureId))
        {
            return null;
        }

        var signature = await _signatureStore.FindByIdAsync(signatureId, cancellationToken);

        if (signature is null || signature.WithdrawnUtc is not null)
        {
            return null;
        }

        signature.WithdrawnUtc = _clock.UtcNow;
        signature.WithdrawnByUserId = userId;
        signature.WithdrawnReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();

        await _signatureStore.UpdateAsync(signature, cancellationToken);

        var document = await _documentStore.FindByIdAsync(signature.DocumentId, cancellationToken);

        foreach (var observer in _observers)
        {
            try
            {
                await observer.WithdrawnAsync(signature, document, cancellationToken);
            }
            catch (Exception ex) when (!ex.IsFatal())
            {
                _logger.LogError(ex, "A waiver signature observer failed for the withdrawn signature '{SignatureId}'.", signature.ItemId);
            }
        }

        return signature;
    }

    /// <inheritdoc/>
    public async Task<bool> CanSignForAsync(string userId, PartyRef party, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(party.Kind))
        {
            return false;
        }

        // Someone new in the user's care: the dependent is made when the user first signs for them.
        if (party.Kind == WaiversConstants.DependentPartyKind && string.IsNullOrEmpty(party.Id))
        {
            return true;
        }

        if (party.IsEmpty)
        {
            return false;
        }

        if (party.Kind == PartyKinds.User && string.Equals(party.Id, userId, StringComparison.Ordinal))
        {
            return true;
        }

        return await _partyMembership.IsMemberAsync(party, userId, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<PartyOption>> GetDependentsAsync(string userId, CancellationToken cancellationToken = default)
    {
        var signatures = await _signatureStore.ListBySignerAsync(userId, WaiversConstants.DependentPartyKind, cancellationToken);

        return signatures
            .Where(signature => !signature.SignedFor.IsEmpty)
            .DistinctBy(signature => signature.SignedFor.Id, StringComparer.Ordinal)
            .Select(signature => new PartyOption(signature.SignedFor.Id, signature.SignedForName))
            .OrderBy(option => option.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<WaiverSignature>> ListForAsync(PartyRef party, CancellationToken cancellationToken = default)
        => _signatureStore.ListForPartyAsync(party, documentIds: null, cancellationToken);

    private static string CleanName(string value)
        => string.IsNullOrWhiteSpace(value)
            ? null
            : string.Join(' ', value.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
}
