using CrestApps.Core;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Proposals.Models;
using CrestApps.OrchardCore.Signatures.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// Takes part in sending, closing and revising estimates that are proposals, under the estimate's own lock.
/// </summary>
internal sealed class ProposalLifecycleHandler : IEstimateLifecycleHandler
{
    private readonly ProposalOfferBuilder _offers;
    private readonly ProposalSigningService _signing;
    private readonly ISignatureRequestService _requests;
    internal readonly IStringLocalizer S;

    public ProposalLifecycleHandler(
        ProposalOfferBuilder offers,
        ProposalSigningService signing,
        ISignatureRequestService requests,
        IStringLocalizer<ProposalLifecycleHandler> stringLocalizer)
    {
        _offers = offers;
        _signing = signing;
        _requests = requests;
        S = stringLocalizer;
    }

    public async Task<IReadOnlyList<string>> SendingAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => estimate.GetProposalTerms() is { RequiresSignature: true } terms
            ? await _offers.FreezeAsync(estimate, terms, cancellationToken)
            : [];

    public async Task<IReadOnlyList<string>> ClosingAsync(Estimate estimate, EstimateStatus status, CancellationToken cancellationToken = default)
    {
        if (estimate.GetProposalOffer() is null)
        {
            return [];
        }

        // One that is closed without an agreement can only be canceled.
        if (estimate.GetProposalConversion()?.ClosedUtc is not null && status != EstimateStatus.Canceled)
        {
            return [S["This proposal was closed without an agreement."]];
        }

        // Its signature request is taken back first, which fails once the client signed. After that nobody can sign it, so
        // it can't be closed and signed at once.
        return await _signing.WithdrawAsync(estimate, S["The proposal was withdrawn."], cancellationToken)
            ? []
            : [S["The client signed this proposal, so it can't be withdrawn, declined or revised. Change its agreement instead."]];
    }

    public async Task<bool> CanCloseAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => estimate.GetProposalOffer() is null
            || estimate.GetProposalConversion() is null && await ProposalSignatures.FindSignedAsync(estimate, _requests, cancellationToken) is null;

    public Task RevisingAsync(Estimate original, Estimate revision, CancellationToken cancellationToken = default)
    {
        if (original.GetProposalTerms() is { } terms)
        {
            // Whoever revises it decides what it says now, so the site doesn't send it by itself.
            terms.IsMadeByPolicy = false;
            revision.Put(terms);
        }

        if (original.GetProposalOffer() is { } offer)
        {
            revision.Terms = offer.TermsTemplate;
        }

        return Task.CompletedTask;
    }
}
