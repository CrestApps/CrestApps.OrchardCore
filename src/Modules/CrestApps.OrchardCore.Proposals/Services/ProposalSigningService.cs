using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Proposals.Models;
using CrestApps.OrchardCore.Signatures;
using CrestApps.OrchardCore.Signatures.Core.Services;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Waivers.Models;
using CrestApps.OrchardCore.Waivers.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// Opens a proposal for its client and takes their signature, on the proposal and on the master agreement at once. The two
/// are separate signature requests: one can be signed and the other not, and the client finishes the rest when they return.
/// </summary>
internal sealed class ProposalSigningService
{
    private readonly ProposalScopes _scopes;
    private readonly ProposalSenderAccess _access;
    private readonly IDistributedLock _distributedLock;
    private readonly ISiteService _siteService;
    private readonly IClock _clock;
    private readonly ILogger _logger;
    internal readonly IStringLocalizer S;

    public ProposalSigningService(
        ProposalScopes scopes,
        ProposalSenderAccess access,
        IDistributedLock distributedLock,
        ISiteService siteService,
        IClock clock,
        ILogger<ProposalSigningService> logger,
        IStringLocalizer<ProposalSigningService> stringLocalizer)
    {
        _scopes = scopes;
        _access = access;
        _distributedLock = distributedLock;
        _siteService = siteService;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <summary>
    /// Opens a proposal for a visitor, and makes what is missing for them to sign.
    /// </summary>
    public async Task<ProposalPage> OpenAsync(string estimateId, SignatureSubmission visitor, CancellationToken cancellationToken = default)
    {
        var page = await _scopes.RunAsync(services => ReadAsync(services, estimateId, cancellationToken));

        if (page.State == ProposalPageState.Open && !IsReady(page))
        {
            page = await PrepareAsync(estimateId, cancellationToken);
        }

        return await CheckVisitorAsync(page, visitor, cancellationToken);
    }

    /// <summary>
    /// Signs every document that still waits. Nothing is signed until the whole answer is good.
    /// </summary>
    public async Task<ProposalPage> SignAsync(string estimateId, ProposalAnswer answer, SignatureSubmission visitor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(answer);

        var page = await OpenAsync(estimateId, visitor, cancellationToken);

        if (page.State != ProposalPageState.Open || !Check(page, answer))
        {
            return page;
        }

        // The master agreement first: a proposal is worth nothing without it, and it is worth something without the
        // proposal. Each is signed under its own lock, on exactly the request the client read, so one that was withdrawn or
        // replaced meanwhile is refused there.
        var errors = page.NeedsWaiver ? await SignAsync(page.Waiver, answer, visitor, cancellationToken) : [];

        if (errors.Count == 0 && !page.IsProposalSigned)
        {
            errors = await SignAsync(page.Proposal, answer, visitor, CancellationToken.None);
        }

        var signed = await OpenAsync(estimateId, visitor, CancellationToken.None);

        // Whoever signed in another tab a moment ago is told that it is signed, not that this answer came too late.
        if (signed.State == ProposalPageState.Open)
        {
            signed.Errors.AddRange(errors);
        }

        return signed;
    }

    /// <summary>
    /// Takes back what a proposal asks to sign.
    /// </summary>
    /// <returns><see langword="false"/> when the client signed the proposal, so it can't be taken back.</returns>
    public async Task<bool> WithdrawAsync(Estimate estimate, string reason, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(estimate);

        var isClosed = estimate.GetProposalConversion()?.ClosedUtc is not null;
        var requests = await _scopes.RunAsync(services => ProposalScopes.Get<ISignatureRequestService>(services).ListForOwnerAsync(ProposalSignatures.OwnerOf(estimate.ItemId), cancellationToken));

        // The signature on one that is closed stays; only the master agreement may still wait.
        foreach (var request in isClosed ? [] : requests)
        {
            if (request.Status == SignatureRequestStatus.Signed)
            {
                return false;
            }

            if (request.Status is SignatureRequestStatus.Declined or SignatureRequestStatus.Revoked)
            {
                continue;
            }

            var result = await RevokeAsync(request.ItemId, reason);

            // Signed or answered a moment ago, or being answered right now: it isn't taken back either way.
            if (!result.Succeeded && result.Request?.Status is not (SignatureRequestStatus.Declined or SignatureRequestStatus.Revoked))
            {
                return false;
            }
        }

        if (estimate.GetProposalSigning()?.WaiverRequestId is { Length: > 0 } waiverRequestId)
        {
            // Signed already or not, the master agreement stands on its own.
            await RevokeAsync(waiverRequestId, reason);
        }

        return true;
    }

    private Task<SignatureRequestResult> RevokeAsync(string requestId, string reason)
        => _scopes.RunAsync(services => ProposalScopes.Get<ISignatureRequestService>(services).RevokeAsync(requestId, _access.UserId, reason, CancellationToken.None));

    private async Task<ProposalPage> ReadAsync(IServiceProvider services, string estimateId, CancellationToken cancellationToken)
    {
        var estimate = await ProposalScopes.Get<IEstimateStore>(services).FindByIdAsync(estimateId, cancellationToken);

        return estimate?.GetProposalOffer() is null
            ? new ProposalPage { State = ProposalPageState.Invalid }
            : await ReadAsync(services, estimate, cancellationToken);
    }

    private async Task<ProposalPage> ReadAsync(IServiceProvider services, Estimate estimate, CancellationToken cancellationToken)
    {
        var requests = ProposalScopes.Get<ISignatureRequestService>(services);
        var offer = estimate.GetProposalOffer();
        var signing = estimate.GetProposalSigning();
        var page = new ProposalPage
        {
            Estimate = estimate,
            Proposal = await requests.FindAsync(signing?.RequestId, cancellationToken),
            Waiver = await requests.FindAsync(signing?.WaiverRequestId, cancellationToken),
        };

        page.State = await GetStateAsync(page);

        if (page.State == ProposalPageState.Open)
        {
            page.CurrentWaiverVersion = await GetWaiverVersionAsync(services, offer, cancellationToken);

            // Until they sign the proposal it takes the version published now. After that, the one they signed with it.
            var waiver = page.IsProposalSigned || signing?.WaiverVersion == page.CurrentWaiverVersion ? page.Waiver : null;
            var hasWaiver = await ProposalSignatures.HasWaiverAsync(estimate, offer, waiver, ProposalScopes.Get<IWaiverComplianceService>(services), cancellationToken);

            page.NeedsWaiver = !hasWaiver;
            page.State = page.IsProposalSigned && hasWaiver ? ProposalPageState.Signed : ProposalPageState.Open;
        }

        return page;
    }

    private static async Task<int> GetWaiverVersionAsync(IServiceProvider services, ProposalOffer offer, CancellationToken cancellationToken)
        => string.IsNullOrEmpty(offer.WaiverDocumentId)
            ? 0
            : (await ProposalScopes.Get<ICatalog<WaiverDocument>>(services).FindByIdAsync(offer.WaiverDocumentId, cancellationToken))?.GetCurrentVersion()?.Number ?? 0;

    private async Task<ProposalPageState> GetStateAsync(ProposalPage page)
    {
        var estimate = page.Estimate;

        if (!string.IsNullOrEmpty(estimate.ReplacedById))
        {
            return ProposalPageState.Replaced;
        }

        switch (estimate.Status)
        {
            case EstimateStatus.Accepted:
            case EstimateStatus.Invoiced:
                return ProposalPageState.Signed;
            case EstimateStatus.Declined:
                return ProposalPageState.Declined;
            case EstimateStatus.Canceled:
                return estimate.GetProposalConversion()?.ClosedUtc is null ? ProposalPageState.Withdrawn : ProposalPageState.Closed;
            case EstimateStatus.Expired:
                return ProposalPageState.Expired;
            case EstimateStatus.Sent:
                break;
            default:
                return ProposalPageState.Invalid;
        }

        // Being closed: it is canceled in a moment.
        if (estimate.GetProposalConversion()?.ClosedUtc is not null)
        {
            return ProposalPageState.Closed;
        }

        // Signed in time, with the master agreement left to sign: its last day doesn't matter any more.
        if (page.IsProposalSigned)
        {
            return ProposalPageState.Open;
        }

        if (page.Proposal?.Status == SignatureRequestStatus.Declined)
        {
            return ProposalPageState.Declined;
        }

        // Without its fingerprint the offer was erased for a privacy request, and nothing could be made of a signature.
        if (page.Proposal?.Status == SignatureRequestStatus.Revoked || string.IsNullOrEmpty(estimate.GetProposalOffer()?.Fingerprint))
        {
            return ProposalPageState.Withdrawn;
        }

        return estimate.ExpiryDate is { } expiry && expiry < await SiteDates.GetTodayAsync(_siteService, _clock)
            ? ProposalPageState.Expired
            : ProposalPageState.Open;
    }

    private bool IsReady(ProposalPage page)
        => (page.IsProposalSigned || IsOpen(page.Proposal)) && (!page.NeedsWaiver || IsOpen(page.Waiver) && page.Estimate.GetProposalSigning()?.WaiverVersion == page.CurrentWaiverVersion);

    private bool IsOpen(SignatureRequest request)
        => request?.GetStatus(_clock.UtcNow) == SignatureRequestStatus.Pending;

    // Makes the requests that are missing, once: two visits at the same moment wait for each other.
    private async Task<ProposalPage> PrepareAsync(string estimateId, CancellationToken cancellationToken)
    {
        var (locker, locked) = await EstimateLocks.TryAcquireAsync(_distributedLock, estimateId);

        if (!locked)
        {
            return new ProposalPage { State = ProposalPageState.Unavailable };
        }

        await using (locker)
        {
            // In a scope of its own, which ends, and so saves, before the lock is released.
            return await _scopes.RunAsync(async services =>
            {
                var page = await ReadAsync(services, estimateId, cancellationToken);

                if (page.State != ProposalPageState.Open)
                {
                    return page;
                }

                var estimate = page.Estimate;
                var offer = estimate.GetProposalOffer();
                var signing = estimate.GetProposalSigning() ?? new ProposalSigning();
                var lifetime = await GetLifetimeAsync(estimate);

                if (!page.IsProposalSigned && !IsOpen(page.Proposal))
                {
                    page.Proposal = page.Proposal is null
                        ? await FindOrCreateRequestAsync(estimate, offer, lifetime, cancellationToken)
                        : await RenewAsync(page.Proposal, cancellationToken);
                    signing.RequestId = page.Proposal?.ItemId;
                }

                if (page.NeedsWaiver && !await PrepareWaiverAsync(services, page, signing, lifetime, cancellationToken))
                {
                    page.Waiver = null;
                }

                if (page.Proposal is null || page.NeedsWaiver && page.Waiver is null)
                {
                    page.State = ProposalPageState.Unavailable;
                }

                // Kept even when only one of them could be made: the next visit makes the other.
                estimate.Put(signing);
                await ProposalScopes.Get<IEstimateStore>(services).UpdateAsync(estimate, cancellationToken);
                await ProposalScopes.Get<ISession>(services).SaveChangesAsync(CancellationToken.None);

                return page;
            });
        }
    }

    // A request that was made while saving its ID here failed is found again by its owner.
    private async Task<SignatureRequest> FindOrCreateRequestAsync(Estimate estimate, ProposalOffer offer, TimeSpan? lifetime, CancellationToken cancellationToken)
    {
        var known = await _scopes.RunAsync(services => ProposalScopes.Get<ISignatureRequestService>(services).ListForOwnerAsync(ProposalSignatures.OwnerOf(estimate.ItemId), cancellationToken));

        if (known.FirstOrDefault(request => request.Status is SignatureRequestStatus.Signed or SignatureRequestStatus.Pending && request.DocumentText?.Contains(offer.Fingerprint, StringComparison.OrdinalIgnoreCase) == true) is { } found)
        {
            return found.Status == SignatureRequestStatus.Signed || IsOpen(found) ? found : await RenewAsync(found, cancellationToken);
        }

        var result = await _scopes.RunAsync(services => ProposalScopes.Get<ISignatureRequestService>(services).CreateAsync(new SignatureRequestCreate
        {
            Owner = ProposalSignatures.OwnerOf(estimate.ItemId),
            DocumentTitle = S["Proposal {0}", estimate.Number],
            DocumentVersion = estimate.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture),
            DocumentText = offer.DocumentHtml,
            DocumentIsHtml = true,
            Signer = new SignatureSigner
            {
                Name = offer.Signer.Name,
                Email = offer.Signer.Email,
                Party = offer.Signer.Party,
            },
            Methods = AssentMethod.Typed | AssentMethod.Drawn,
            Lifetime = lifetime,
            RequestedByUserId = offer.SentByUserId,
        }, CancellationToken.None));

        if (result.Succeeded && result.Request.DocumentText.Contains(offer.Fingerprint, StringComparison.Ordinal))
        {
            return result.Request;
        }

        _logger.LogError("The proposal '{EstimateId}' can't be opened for signing: {Errors}", estimate.ItemId.SanitizeLogValue(), string.Join(" ", result.Errors).SanitizeLogValue());

        return null;
    }

    private async Task<bool> PrepareWaiverAsync(IServiceProvider services, ProposalPage page, ProposalSigning signing, TimeSpan? lifetime, CancellationToken cancellationToken)
    {
        var estimate = page.Estimate;
        var offer = estimate.GetProposalOffer();
        var version = page.CurrentWaiverVersion;

        // The version that was asked for before is not the one to sign now.
        if (page.Waiver is not null && signing.WaiverVersion == version && page.Waiver.Status == SignatureRequestStatus.Pending)
        {
            page.Waiver = IsOpen(page.Waiver) ? page.Waiver : await RenewAsync(page.Waiver, cancellationToken);

            return page.Waiver is not null;
        }

        if (page.Waiver?.Status == SignatureRequestStatus.Pending)
        {
            await RevokeAsync(page.Waiver.ItemId, S["A newer version of the document was published."]);
        }

        var client = ProposalSignatures.ClientOf(estimate);
        var result = await _scopes.RunAsync(child => ProposalScopes.Get<IWaiverSigningLinkService>(child).CreateAsync(new WaiverSigningLinkCreate
        {
            DocumentId = offer.WaiverDocumentId,
            SignedFor = client,
            Relationship = client.Kind == PartyKinds.Account ? WaiverSignerRelationship.Other : WaiverSignerRelationship.Self,
            SignerName = offer.Signer.Name,
            SignerEmail = offer.Signer.Email,
            Lifetime = lifetime,
            RequestedByUserId = offer.SentByUserId,
        }, CancellationToken.None));

        if (!result.Succeeded)
        {
            _logger.LogError("The master agreement of the proposal '{EstimateId}' can't be opened for signing: {Errors}", estimate.ItemId.SanitizeLogValue(), string.Join(" ", result.Errors).SanitizeLogValue());

            return false;
        }

        page.Waiver = result.Request;
        signing.WaiverRequestId = result.Request.ItemId;
        signing.WaiverVersion = version;

        return true;
    }

    private async Task<SignatureRequest> RenewAsync(SignatureRequest request, CancellationToken cancellationToken)
    {
        var result = await _scopes.RunAsync(services => ProposalScopes.Get<ISignatureRequestService>(services).RenewLinkAsync(request.ItemId, sendEmail: false, cancellationToken));

        return result.Succeeded || result.Request?.Status == SignatureRequestStatus.Signed ? result.Request : null;
    }

    // It can be signed until the end of its last day where the site is, and no longer.
    private async Task<TimeSpan?> GetLifetimeAsync(Estimate estimate)
    {
        if (estimate.ExpiryDate is not { } expiry)
        {
            return null;
        }

        var left = await SiteDates.ToUtcAsync(_siteService, _clock, expiry.AddDays(1)) - _clock.UtcNow;

        // Past it, only the master agreement of a proposal signed in time is still made.
        return left > TimeSpan.Zero ? left : null;
    }

    private async Task<ProposalPage> CheckVisitorAsync(ProposalPage page, SignatureSubmission visitor, CancellationToken cancellationToken)
    {
        if (visitor is null || page.Proposal is null)
        {
            return page;
        }

        // The signature request knows who it is for. Whoever is signed in as someone else sees nothing of the proposal.
        var state = await _scopes.RunAsync(async services =>
        {
            var token = ProposalScopes.Get<SignatureLinks>(services).CreateToken(page.Proposal);

            return (await ProposalScopes.Get<ISignatureRequestService>(services).OpenAsync(token, visitor, cancellationToken)).State;
        });

        return state == SignatureLinkState.WrongPerson ? new ProposalPage { State = ProposalPageState.WrongPerson } : page;
    }

    private bool Check(ProposalPage page, ProposalAnswer answer)
    {
        var signsProposal = !page.IsProposalSigned;

        if (signsProposal && !string.Equals(answer.RequestId, page.Proposal.ItemId, StringComparison.Ordinal) ||
            page.NeedsWaiver && !string.Equals(answer.WaiverRequestId, page.Waiver.ItemId, StringComparison.Ordinal))
        {
            Fail(string.Empty, S["What there is to sign changed while you read it. Read it again, then sign."]);

            return false;
        }

        var name = SignerNames.Clean(answer.SignerName);

        if (string.IsNullOrEmpty(name) || name.Length > SignaturesConstants.MaxNameLength)
        {
            Fail(nameof(ProposalAnswer.SignerName), S["Enter your full name."]);
        }

        if (answer.Method is not (AssentMethod.Typed or AssentMethod.Drawn) || !page.Methods.HasFlag(answer.Method))
        {
            Fail(string.Empty, S["Choose a way to sign."]);
        }

        if (signsProposal && !answer.AgreesToProposal)
        {
            Fail(nameof(ProposalAnswer.AgreesToProposal), S["Confirm that you read and agree to the proposal."]);
        }

        if (page.NeedsWaiver && !answer.AgreesToWaiver)
        {
            Fail(nameof(ProposalAnswer.AgreesToWaiver), S["Confirm that you read and agree to {0}.", page.Waiver.DocumentTitle]);
        }

        return page.Errors.Count == 0;

        void Fail(string member, string message)
            => page.Errors.Add(KeyValuePair.Create(member, message));
    }

    private async Task<List<KeyValuePair<string, string>>> SignAsync(SignatureRequest request, ProposalAnswer answer, SignatureSubmission visitor, CancellationToken cancellationToken)
    {
        var result = await _scopes.RunAsync(services => ProposalScopes.Get<ISignatureRequestService>(services).SignAsync(
            ProposalScopes.Get<SignatureLinks>(services).CreateToken(request),
            new SignatureSubmission
            {
                Method = answer.Method,
                SignerName = answer.SignerName,
                TypedName = answer.TypedName,
                DrawnImage = answer.DrawnImage,
                Agreed = true,
                RemoteAddress = answer.RemoteAddress,
                UserAgent = answer.UserAgent,
                UserId = visitor?.UserId,
                UserEmail = visitor?.UserEmail,
            },
            cancellationToken));

        return [.. result.Errors.Select(error => KeyValuePair.Create(result.GetMemberName(error), error))];
    }
}
