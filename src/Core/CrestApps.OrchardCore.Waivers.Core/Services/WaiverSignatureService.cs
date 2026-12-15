using System.ComponentModel.DataAnnotations;
using CrestApps.Core;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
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
    private const string DrawnSignaturePrefix = "data:image/png;base64,";
    private const int MaxNameLength = 200;

    private static readonly byte[] _pngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private readonly WaiverDocumentStore _documentStore;
    private readonly WaiverSignatureStore _signatureStore;
    private readonly IPartyMembershipService _partyMembership;
    private readonly IEnumerable<IWaiverSignatureObserver> _observers;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public WaiverSignatureService(
        WaiverDocumentStore documentStore,
        WaiverSignatureStore signatureStore,
        IPartyMembershipService partyMembership,
        IEnumerable<IWaiverSignatureObserver> observers,
        IClock clock,
        ILogger<WaiverSignatureService> logger,
        IStringLocalizer<WaiverSignatureService> stringLocalizer)
    {
        _documentStore = documentStore;
        _signatureStore = signatureStore;
        _partyMembership = partyMembership;
        _observers = observers;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<WaiverSignResult> SignAsync(WaiverSignRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var errors = new List<ValidationResult>();
        var document = string.IsNullOrWhiteSpace(request.DocumentId)
            ? null
            : await _documentStore.FindByIdAsync(request.DocumentId, cancellationToken);

        if (document is null || !document.CanBeSigned())
        {
            errors.Add(new ValidationResult(S["This document can't be signed now."], [nameof(WaiverSignRequest.DocumentId)]));

            return new WaiverSignResult
            {
                Errors = errors,
            };
        }

        var version = document.GetCurrentVersion();

        if (request.VersionNumber != version.Number)
        {
            errors.Add(new ValidationResult(S["The text changed while you read it. Read the new version, then sign it."], [nameof(WaiverSignRequest.VersionNumber)]));
        }

        if (string.IsNullOrWhiteSpace(request.SignerUserId))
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
        var onBehalf = party != self;
        var signedForName = onBehalf ? CleanName(request.SignedForName) : signerName;
        var relationship = onBehalf ? request.Relationship : WaiverSignerRelationship.Self;

        if (onBehalf)
        {
            if (!document.AllowSigningOnBehalf)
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

        if (request.Method is not (WaiverSignatureMethods.Typed or WaiverSignatureMethods.Drawn) || !document.SignatureMethods.HasFlag(request.Method))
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
        else
        {
            drawn = request.DrawnSignature?.Trim();

            if (!IsDrawnSignature(drawn))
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

        var signature = new WaiverSignature
        {
            ItemId = UniqueId.GenerateId(),
            DocumentId = document.ItemId,
            VersionNumber = version.Number,
            SignedFor = party,
            SignedForName = signedForName,
            SignerUserId = request.SignerUserId,
            SignerName = signerName,
            Relationship = relationship,
            Method = request.Method,
            TypedSignature = typed,
            DrawnSignature = drawn,
            SignedUtc = _clock.UtcNow,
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

    /// <summary>
    /// Gets whether a value is a PNG picture sent as a data URL, small enough to keep.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> when it is a PNG data URL.</returns>
    internal static bool IsDrawnSignature(string value)
    {
        if (string.IsNullOrEmpty(value)
            || value.Length > WaiversConstants.MaxDrawnSignatureLength
            || !value.StartsWith(DrawnSignaturePrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var data = value.AsSpan(DrawnSignaturePrefix.Length);
        var bytes = new byte[(data.Length * 3 / 4) + 3];

        return Convert.TryFromBase64Chars(data, bytes, out var written)
            && written > _pngSignature.Length
            && bytes.AsSpan(0, _pngSignature.Length).SequenceEqual(_pngSignature);
    }

    private static string CleanName(string value)
        => string.IsNullOrWhiteSpace(value)
            ? null
            : string.Join(' ', value.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
}
