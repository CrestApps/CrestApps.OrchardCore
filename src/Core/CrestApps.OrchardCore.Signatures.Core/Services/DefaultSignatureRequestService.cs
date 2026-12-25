using System.Globalization;
using System.Net;
using CrestApps.Core;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Attachments.Services;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.SensitiveData;
using CrestApps.OrchardCore.Signatures.Core.FollowUps;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore;
using OrchardCore.Infrastructure.Html;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.Signatures.Core.Services;

/// <summary>
/// The default <see cref="ISignatureRequestService"/>. A request is answered once: everything that changes a request
/// (signing, declining, revoking and making a new link) runs one at a time per request under a distributed lock, on a
/// fresh copy of the request, and commits before the lock is released. The store also checks the request's version, so
/// two servers that share no distributed lock still can't both change it. The certificate and the observers follow once the
/// change is saved (<see cref="SignatureFollowUps"/>), so none of them can lose or hold up an answer.
/// </summary>
public sealed class DefaultSignatureRequestService : ISignatureRequestService
{
    private const int MaxReasonLength = 2000;

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(2);

    private readonly SignatureRequestStore _store;
    private readonly SignatureLinkTokens _tokens;
    private readonly SignatureLinks _links;
    private readonly SignatureFollowUps _followUps;
    private readonly IAssentEvidenceFactory _evidence;
    private readonly IHtmlSanitizerService _sanitizer;
    private readonly ISiteService _siteService;
    private readonly IDistributedLock _distributedLock;
    private readonly ILocalClock _localClock;
    private readonly IServiceProvider _services;
    private readonly ISession _session;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultSignatureRequestService"/> class.
    /// </summary>
    public DefaultSignatureRequestService(
        SignatureRequestStore store,
        SignatureLinkTokens tokens,
        SignatureLinks links,
        SignatureFollowUps followUps,
        IAssentEvidenceFactory evidence,
        IHtmlSanitizerService sanitizer,
        ISiteService siteService,
        IDistributedLock distributedLock,
        ILocalClock localClock,
        IServiceProvider services,
        ISession session,
        IClock clock,
        ILogger<DefaultSignatureRequestService> logger,
        IStringLocalizer<DefaultSignatureRequestService> stringLocalizer)
    {
        _store = store;
        _tokens = tokens;
        _links = links;
        _followUps = followUps;
        _evidence = evidence;
        _sanitizer = sanitizer;
        _siteService = siteService;
        _distributedLock = distributedLock;
        _localClock = localClock;
        _services = services;
        _session = session;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<SignatureRequestResult> CreateAsync(SignatureRequestCreate request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var result = new SignatureRequestResult();
        var signer = request.Signer ?? new SignatureSigner();
        var name = SignerNames.Clean(signer.Name);
        var email = Clean(signer.Email);
        var title = Clean(request.DocumentTitle);

        // The HTML kept is the HTML shown and hashed, so what the person sees is exactly what the hash proves. What a page
        // would hide goes first, or the person would sign, and the certificate print, words nobody showed them.
        var documentText = request.DocumentIsHtml && request.DocumentText is not null
            ? HiddenContent.Remove(_sanitizer.Sanitize(request.DocumentText)).Trim()
            : request.DocumentText;

        if (request.Owner.IsEmpty)
        {
            result.Fail(S["Say which record the document belongs to."]);
        }

        if (string.IsNullOrEmpty(title))
        {
            result.Fail(S["Give the document a title."]);
        }

        if (string.IsNullOrWhiteSpace(documentText))
        {
            result.Fail(S["Give the text to sign."]);
        }
        else if (documentText.Length > SignaturesConstants.MaxDocumentLength)
        {
            result.Fail(S["The text to sign is too long."]);
        }

        if (string.IsNullOrEmpty(name) || name.Length > SignaturesConstants.MaxNameLength)
        {
            result.Fail(S["Enter the full name of the person who signs."]);
        }
        else if (!SignerNames.IsValid(name))
        {
            result.Fail(S["The name of the person who signs can't have emoji or other symbols."]);
        }

        if (email is not null && (!email.Contains('@', StringComparison.Ordinal) || email.Length > 254))
        {
            result.Fail(S["Enter a valid e-mail address for the person who signs."]);
        }

        if (request.SendEmail && email is null)
        {
            result.Fail(S["Enter the e-mail address to send the signing link to."]);
        }

        var methods = request.Methods & AssentMethod.All;

        if (request.Lifetime is { } requested && requested <= TimeSpan.Zero)
        {
            result.Fail(S["The link must work for some time."]);
        }

        if (!result.Succeeded)
        {
            return result;
        }

        var settings = (await _siteService.GetSiteSettingsAsync())?.GetOrCreate<SignatureSettings>() ?? new SignatureSettings();
        var (consentText, consentVersion) = request.ConsentText is null
            ? await _evidence.GetConsentTextAsync()
            : (request.ConsentText.Trim(), request.ConsentTextVersion);
        var now = DateTime.SpecifyKind(_clock.UtcNow, DateTimeKind.Utc);
        var signatureRequest = new SignatureRequest
        {
            ItemId = UniqueId.GenerateId(),
            Owner = request.Owner,
            DocumentTitle = title,
            DocumentVersion = Clean(request.DocumentVersion),
            DocumentText = documentText,
            DocumentIsHtml = request.DocumentIsHtml,
            DocumentSha256 = AssentHashing.Sha256(documentText),
            Signer = new SignatureSigner
            {
                Name = name,
                Email = email,
                UserId = Clean(signer.UserId),
                Party = signer.Party,
            },
            ConsentText = consentText,
            ConsentTextVersion = consentVersion,
            Methods = methods == AssentMethod.None ? AssentMethod.All : methods,
            Message = Clean(request.Message),
            Status = SignatureRequestStatus.Pending,
            CreatedUtc = now,
            LinkLifetime = request.Lifetime,
            ExpiresUtc = now + (request.Lifetime ?? GetLifetime(settings)),
            RequestedByUserId = Clean(request.RequestedByUserId),
            RequestedByName = Clean(request.RequestedByName),
        };

        request.Initialize?.Invoke(signatureRequest);

        if (!AssentHashing.Matches(signatureRequest.DocumentText, signatureRequest.DocumentSha256))
        {
            throw new InvalidOperationException($"{nameof(SignatureRequestCreate)}.{nameof(SignatureRequestCreate.Initialize)} must not change the text to sign.");
        }

        result.Request = signatureRequest;
        result.Token = _links.Renew(signatureRequest);
        result.SignUrl = await _links.GetUrlAsync(result.Token);

        var followUps = await _followUps.AddAsync(signatureRequest, SignatureRequestEvent.Requested, cancellationToken);

        // Saved before anyone hears of it, so no one is sent a link to a request that was never kept.
        await _store.CreateAsync(signatureRequest, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);

        if (request.SendEmail)
        {
            result.EmailSent = await SendLinkAsync(signatureRequest, result.SignUrl, cancellationToken);
        }

        await _followUps.RunAsync(followUps);

        return result;
    }

    /// <inheritdoc/>
    public async Task<SignatureRequest> FindAsync(string requestId, CancellationToken cancellationToken = default)
        => string.IsNullOrWhiteSpace(requestId) ? null : await _store.FindByIdAsync(requestId, cancellationToken);

    /// <inheritdoc/>
    public async Task<SignatureLink> OpenAsync(string token, SignatureSubmission visitor = null, CancellationToken cancellationToken = default)
    {
        if (!_tokens.TryRead(token, out var requestId, out var nonce))
        {
            return new SignatureLink { State = SignatureLinkState.Invalid };
        }

        // Opening a link never changes the request: expiry is read from its time, so a page view can't write over an
        // answer given meanwhile.
        var request = await _store.FindByIdAsync(requestId, cancellationToken);

        return new SignatureLink
        {
            Request = request,
            State = GetState(request, nonce, visitor),
        };
    }

    /// <inheritdoc/>
    public async Task<SignatureRequestResult> SignAsync(string token, SignatureSubmission submission, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(submission);

        var result = new SignatureRequestResult();

        if (!_tokens.TryRead(token, out var requestId, out var nonce))
        {
            result.LinkState = SignatureLinkState.Invalid;

            return result.Fail(S["This signing link is not valid."]);
        }

        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(LockKey(requestId), _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return await BusyAsync(result, requestId, nonce, submission, cancellationToken);
        }

        SignatureRequest request;
        IReadOnlyList<SignatureFollowUp> followUps;

        await using (locker)
        {
            request = await _store.FindFreshAsync(requestId, cancellationToken);
            result.Request = request;
            result.LinkState = GetState(request, nonce, submission);

            if (result.LinkState != SignatureLinkState.Open)
            {
                return result.Fail(GetStateMessage(result.LinkState));
            }

            if (!AssentHashing.Matches(request.DocumentText, request.DocumentSha256))
            {
                // The text kept is no longer the text hashed when the request was made, so no signature of it can stand.
                _logger.LogError("The text of the signature request '{RequestId}' no longer matches its SHA-256; it can't be signed.", request.ItemId.SanitizeLogValue());

                return result.Fail(S["This document can't be signed now. Ask the sender for a new link."]);
            }

            var signerName = SignerNames.Clean(submission.SignerName) ?? request.Signer.Name;

            Validate(request, submission, signerName, result);

            if (!result.Succeeded)
            {
                return result;
            }

            // Whoever is signed in counts as the signer only when the request names them. The computer may be someone else's.
            var signedInUserId = Clean(submission.UserId);
            var isSigner = IsSigner(request, submission);

            request.Evidence = await _evidence.CreateAsync(new AssentCapture
            {
                Method = submission.Method,
                SignerName = signerName,
                SignerEmail = request.Signer.Email,
                SignerUserId = isSigner ? signedInUserId : null,
                OtherSignedInUserId = isSigner ? null : signedInUserId,
                SignerParty = request.Signer.Party,
                DocumentTitle = request.DocumentTitle,
                DocumentVersion = request.DocumentVersion,
                DocumentSha256 = request.DocumentSha256,
                ConsentText = request.ConsentText,
                ConsentTextVersion = request.ConsentTextVersion,
                TypedName = SignerNames.Clean(submission.TypedName),
                DrawnImage = submission.DrawnImage,
                RemoteAddress = submission.RemoteAddress,
                UserAgent = submission.UserAgent,
                SignatureRequestId = request.ItemId,
            }, cancellationToken);
            request.Status = SignatureRequestStatus.Signed;
            request.ClosedUtc = request.Evidence.SignedUtc;

            followUps = await _followUps.AddAsync(request, SignatureRequestEvent.Signed, CancellationToken.None);

            await _store.UpdateAsync(request, CancellationToken.None);

            // Committed before the lock is released, so a second submit of the same link sees the request signed. A
            // signer who closes the page now doesn't undo the signature they gave. What has to follow is saved with it.
            await _session.SaveChangesAsync(CancellationToken.None);
        }

        await _followUps.RunAsync(followUps);

        // The certificate was noted on the request in a scope of its own, so the request is read again.
        result.Request = await _store.FindFreshAsync(requestId, CancellationToken.None);

        return result;
    }

    /// <inheritdoc/>
    public async Task<SignatureRequestResult> DeclineAsync(string token, string reason, SignatureSubmission submission = null, CancellationToken cancellationToken = default)
    {
        var result = new SignatureRequestResult();

        if (!_tokens.TryRead(token, out var requestId, out var nonce))
        {
            result.LinkState = SignatureLinkState.Invalid;

            return result.Fail(S["This signing link is not valid."]);
        }

        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(LockKey(requestId), _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return await BusyAsync(result, requestId, nonce, submission, cancellationToken);
        }

        SignatureRequest request;
        IReadOnlyList<SignatureFollowUp> followUps;

        await using (locker)
        {
            request = await _store.FindFreshAsync(requestId, cancellationToken);
            result.Request = request;
            result.LinkState = GetState(request, nonce, submission);

            if (result.LinkState != SignatureLinkState.Open)
            {
                return result.Fail(GetStateMessage(result.LinkState));
            }

            // Kept on the request and copied to the timeline of the record, so a number typed here would stay in both.
            request.DeclineReason = AccountNumberMask.Apply(Clean(reason), MaxReasonLength);
            request.Status = SignatureRequestStatus.Declined;
            request.ClosedUtc = DateTime.SpecifyKind(_clock.UtcNow, DateTimeKind.Utc);

            followUps = await _followUps.AddAsync(request, SignatureRequestEvent.Declined, CancellationToken.None);

            await _store.UpdateAsync(request, CancellationToken.None);
            await _session.SaveChangesAsync(CancellationToken.None);
        }

        await _followUps.RunAsync(followUps);

        return result;
    }

    /// <inheritdoc/>
    public async Task<SignatureRequestResult> RevokeAsync(string requestId, string userId, string reason, CancellationToken cancellationToken = default)
    {
        var result = new SignatureRequestResult();

        if (string.IsNullOrWhiteSpace(requestId))
        {
            return result.Fail(S["The signature request was not found."]);
        }

        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(LockKey(requestId), _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return result.Fail(S["The document is being answered. Try again in a moment."]);
        }

        SignatureRequest request;
        IReadOnlyList<SignatureFollowUp> followUps;

        await using (locker)
        {
            request = await _store.FindFreshAsync(requestId, cancellationToken);
            result.Request = request;

            if (request is null)
            {
                return result.Fail(S["The signature request was not found."]);
            }

            if (request.GetStatus(_clock.UtcNow) is not SignatureRequestStatus.Pending and not SignatureRequestStatus.Expired)
            {
                return result.Fail(S["Only a request that waits for a signature, or that expired, can be revoked."]);
            }

            request.Status = SignatureRequestStatus.Revoked;
            request.ClosedUtc = DateTime.SpecifyKind(_clock.UtcNow, DateTimeKind.Utc);
            request.RevokedByUserId = Clean(userId);
            request.RevokeReason = AccountNumberMask.Apply(Clean(reason), MaxReasonLength);

            followUps = await _followUps.AddAsync(request, SignatureRequestEvent.Revoked, CancellationToken.None);

            await _store.UpdateAsync(request, CancellationToken.None);
            await _session.SaveChangesAsync(CancellationToken.None);
        }

        await _followUps.RunAsync(followUps);

        return result;
    }

    /// <inheritdoc/>
    public async Task<SignatureRequestResult> RenewLinkAsync(string requestId, bool sendEmail, CancellationToken cancellationToken = default)
    {
        var result = new SignatureRequestResult();

        if (string.IsNullOrWhiteSpace(requestId))
        {
            return result.Fail(S["The signature request was not found."]);
        }

        // Under the same lock as signing: without it, a new link made while the person signs would write the request back
        // as waiting and lose their signature.
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(LockKey(requestId), _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return result.Fail(S["The document is being answered. Try again in a moment."]);
        }

        SignatureRequest request;
        IReadOnlyList<SignatureFollowUp> followUps;

        await using (locker)
        {
            request = await _store.FindFreshAsync(requestId, cancellationToken);
            result.Request = request;

            if (request is null)
            {
                return result.Fail(S["The signature request was not found."]);
            }

            if (request.GetStatus(_clock.UtcNow) is not SignatureRequestStatus.Pending and not SignatureRequestStatus.Expired)
            {
                return result.Fail(S["Only a request that waits for a signature, or that expired, gets a new link."]);
            }

            if (sendEmail && string.IsNullOrEmpty(request.Signer.Email))
            {
                return result.Fail(S["The request has no e-mail address to send the link to."]);
            }

            var now = DateTime.SpecifyKind(_clock.UtcNow, DateTimeKind.Utc);
            var settings = (await _siteService.GetSiteSettingsAsync())?.GetOrCreate<SignatureSettings>() ?? new SignatureSettings();

            // A new link restarts the time to sign, so an expired request opens again. A request that asked for its own
            // time to sign gets that time again.
            request.Status = SignatureRequestStatus.Pending;
            request.ClosedUtc = null;
            request.ExpiresUtc = now + (request.LinkLifetime ?? GetLifetime(settings));

            result.Token = _links.Renew(request);
            result.SignUrl = await _links.GetUrlAsync(result.Token);

            followUps = await _followUps.AddAsync(request, SignatureRequestEvent.Requested, CancellationToken.None);

            await _store.UpdateAsync(request, CancellationToken.None);
            await _session.SaveChangesAsync(CancellationToken.None);
        }

        if (sendEmail)
        {
            result.EmailSent = await SendLinkAsync(request, result.SignUrl, cancellationToken);
        }

        await _followUps.RunAsync(followUps);

        return result;
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<SignatureRequest>> ListForOwnerAsync(RecordRef owner, CancellationToken cancellationToken = default)
        => _store.ListForOwnerAsync(owner, cancellationToken);

    /// <inheritdoc/>
    public async Task<bool> DeleteAsync(string requestId, CancellationToken cancellationToken = default)
    {
        var request = string.IsNullOrWhiteSpace(requestId) ? null : await _store.FindByIdAsync(requestId, cancellationToken);

        if (request is null || request.GetStatus(_clock.UtcNow) == SignatureRequestStatus.Pending)
        {
            return false;
        }

        if (_services.GetService<IAttachmentService>() is { } attachments)
        {
            // Every copy ever kept for the request, not only the last one noted on it.
            foreach (var attachment in await attachments.ListAsync(new RecordRef(SignaturesConstants.RecordKind, request.ItemId), cancellationToken))
            {
                await attachments.DeleteAsync(attachment.ItemId, cancellationToken);
            }
        }

        await _store.DeleteAsync(request, cancellationToken);

        return true;
    }

    /// <summary>
    /// Gets what a link opens for a request, and for the person signed in, when a submission says who it is.
    /// </summary>
    /// <param name="request">The request the link names, or <see langword="null"/> when it is gone.</param>
    /// <param name="nonce">The value the link holds.</param>
    /// <param name="submission">Who uses the link, or <see langword="null"/>.</param>
    /// <returns>The state.</returns>
    internal SignatureLinkState GetState(SignatureRequest request, string nonce, SignatureSubmission submission)
    {
        if (request is null)
        {
            return SignatureLinkState.Invalid;
        }

        // Checked before the status: only the current link, in the hands of the person it is for, says how the request
        // ended and opens the signed copy. A replaced link may have gone to someone else.
        if (!string.Equals(request.LinkNonce, nonce, StringComparison.Ordinal))
        {
            return SignatureLinkState.Replaced;
        }

        if (IsWrongPerson(request, submission))
        {
            return SignatureLinkState.WrongPerson;
        }

        return request.GetStatus(_clock.UtcNow) switch
        {
            SignatureRequestStatus.Pending => SignatureLinkState.Open,
            SignatureRequestStatus.Signed => SignatureLinkState.Signed,
            SignatureRequestStatus.Declined => SignatureLinkState.Declined,
            SignatureRequestStatus.Revoked => SignatureLinkState.Revoked,
            SignatureRequestStatus.Expired => SignatureLinkState.Expired,
            _ => SignatureLinkState.Invalid,
        };
    }

    /// <summary>
    /// Gets whether the signed-in user is not the person the request is for: another user than the one it names, as its user
    /// or as its party, or a user with another e-mail address when it names none.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="submission">Who uses the link.</param>
    /// <returns><see langword="true"/> when someone else is signed in.</returns>
    public static bool IsWrongPerson(SignatureRequest request, SignatureSubmission submission)
    {
        if (submission is null || string.IsNullOrEmpty(submission.UserId))
        {
            return false;
        }

        if (request.Signer.GetUserId() is { } named)
        {
            return !string.Equals(named, submission.UserId.Trim(), StringComparison.Ordinal);
        }

        return !string.IsNullOrEmpty(request.Signer.Email)
            && !string.IsNullOrEmpty(submission.UserEmail)
            && !string.Equals(request.Signer.Email, submission.UserEmail.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Gets whether the signed-in user is the person the request is for: the user it names, as its user or as its party, or,
    /// when it names none, a user with the e-mail address it was sent to.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="submission">Who uses the link.</param>
    /// <returns><see langword="true"/> when the request says so; <see langword="false"/> also when nothing tells.</returns>
    internal static bool IsSigner(SignatureRequest request, SignatureSubmission submission)
    {
        if (string.IsNullOrWhiteSpace(submission?.UserId))
        {
            return false;
        }

        if (request.Signer.GetUserId() is { } named)
        {
            return string.Equals(named, submission.UserId.Trim(), StringComparison.Ordinal);
        }

        return !string.IsNullOrEmpty(request.Signer.Email)
            && string.Equals(request.Signer.Email, submission.UserEmail?.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private void Validate(SignatureRequest request, SignatureSubmission submission, string signerName, SignatureRequestResult result)
    {
        if (string.IsNullOrEmpty(signerName) || signerName.Length > SignaturesConstants.MaxNameLength)
        {
            result.Fail(S["Enter your full name."], nameof(SignatureSubmission.SignerName));
        }
        else if (!SignerNames.IsValid(signerName))
        {
            result.Fail(S["Your name can't have emoji or other symbols."], nameof(SignatureSubmission.SignerName));
        }

        if (submission.Method is not (AssentMethod.Typed or AssentMethod.Drawn or AssentMethod.Click) || !request.Methods.HasFlag(submission.Method))
        {
            result.Fail(S["Choose a way to sign this document."]);
        }
        else if (submission.Method == AssentMethod.Typed)
        {
            var typed = SignerNames.Clean(submission.TypedName);

            if (string.IsNullOrEmpty(typed) || !string.Equals(typed, signerName, StringComparison.OrdinalIgnoreCase))
            {
                result.Fail(S["Type your full name, as you entered it above, to sign."]);
            }
        }
        else if (submission.Method == AssentMethod.Drawn && !DrawnSignatureImage.IsValid(submission.DrawnImage?.Trim()))
        {
            result.Fail(S["Draw your signature in the box."]);
        }

        if (!submission.Agreed)
        {
            result.Fail(S["Confirm that you read and agree to the document."]);
        }
    }

    private string GetStateMessage(SignatureLinkState state)
        => state switch
        {
            SignatureLinkState.Signed => S["This document was signed already."],
            SignatureLinkState.Declined => S["This request was declined."],
            SignatureLinkState.Revoked => S["This request was taken back by the sender."],
            SignatureLinkState.Expired => S["This signing link has expired."],
            SignatureLinkState.Replaced => S["A newer signing link was sent. Use the newest link you received."],
            SignatureLinkState.WrongPerson => S["This signing link is for someone else."],
            _ => S["This signing link is not valid."],
        };

    private static TimeSpan GetLifetime(SignatureSettings settings)
        => TimeSpan.FromDays(Math.Clamp(settings.LinkLifetimeDays, 1, 3650));

    // Someone else holds the request: the page shows where it stands, so the person can try again.
    private async Task<SignatureRequestResult> BusyAsync(SignatureRequestResult result, string requestId, string nonce, SignatureSubmission submission, CancellationToken cancellationToken)
    {
        result.Request = await _store.FindByIdAsync(requestId, cancellationToken);
        result.LinkState = GetState(result.Request, nonce, submission);

        return result.Fail(S["The document is being answered. Try again in a moment."]);
    }

    private async Task<bool> SendLinkAsync(SignatureRequest request, string signUrl, CancellationToken cancellationToken)
    {
        try
        {
            return await SendLinkCoreAsync(request, signUrl, cancellationToken);
        }
        catch (Exception ex) when (!ex.IsFatal())
        {
            // The request is saved and its link works; whoever asked for it is told the e-mail was not sent.
            _logger.LogError(ex, "The signing link of the signature request '{RequestId}' could not be e-mailed.", request.ItemId.SanitizeLogValue());

            return false;
        }
    }

    private async Task<bool> SendLinkCoreAsync(SignatureRequest request, string signUrl, CancellationToken cancellationToken)
    {
        var sender = _services.GetService<ITemplatedEmailSender>();

        if (sender is not { CanSend: true } || string.IsNullOrEmpty(signUrl))
        {
            return false;
        }

        var expires = await _localClock.ConvertToLocalAsync(new DateTimeOffset(DateTime.SpecifyKind(request.ExpiresUtc, DateTimeKind.Utc)));

        return await sender.SendAsync(new TemplatedEmail
        {
            Kind = SignaturesConstants.EmailKinds.Request,
            To = request.Signer.Email,
            Reference = request.ItemId,
            Source = new RecordRef(SignaturesConstants.RecordKind, request.ItemId),
        }, _ =>
        {
            var subject = S["Please sign: {0}", request.DocumentTitle].Value;
            var note = string.IsNullOrEmpty(request.Message) ? null : request.Message;
            var expiry = S["The link works until {0}.", expires.ToString("g", CultureInfo.CurrentCulture)].Value;
            var greeting = S["Hello {0},", request.Signer.Name].Value;
            var ask = S["You are asked to sign {0}. Open the link to read it and sign it; no account is needed.", request.DocumentTitle].Value;

            return Task.FromResult(new TemplatedEmailContent
            {
                Subject = subject,
                Text = string.Join(Environment.NewLine + Environment.NewLine, new[] { greeting, ask, note, signUrl, expiry }.Where(line => !string.IsNullOrEmpty(line))),
                Html = $"<p>{WebUtility.HtmlEncode(greeting)}</p><p>{WebUtility.HtmlEncode(ask)}</p>"
                    + (note is null ? string.Empty : $"<p>{WebUtility.HtmlEncode(note)}</p>")
                    + $"<p><a href=\"{WebUtility.HtmlEncode(signUrl)}\">{WebUtility.HtmlEncode(S["Read and sign"].Value)}</a></p><p>{WebUtility.HtmlEncode(expiry)}</p>",
                Values = new Dictionary<string, string>
                {
                    ["SignUrl"] = signUrl,
                    ["DocumentTitle"] = request.DocumentTitle,
                    ["SignerName"] = request.Signer.Name,
                },
            });
        }, cancellationToken);
    }

    private static string LockKey(string requestId)
        => "Signatures:Request:" + requestId;

    private static string Clean(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
