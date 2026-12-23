using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Proposals.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Proposals.FollowUps;

/// <summary>
/// Follows up on a proposal from the day it is sent until the client answers.
/// </summary>
internal sealed class ProposalFollowUpObserver : IEstimateObserver
{
    private readonly IFollowUpService _followUps;
    internal readonly IStringLocalizer S;

    public ProposalFollowUpObserver(IFollowUpService followUps, IStringLocalizer<ProposalFollowUpObserver> stringLocalizer)
    {
        _followUps = followUps;
        S = stringLocalizer;
    }

    public Task SentAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => estimate.GetProposalOffer() is { } offer && estimate.SentUtc is { } sent
            ? _followUps.ScheduleAsync(new FollowUpRequest
            {
                Kind = ProposalsConstants.FollowUpKind,
                Subject = ProposalSignatures.OwnerOf(estimate.ItemId),
                AnchorUtc = sent,
                Recipient = offer.Signer.Party,
            }, cancellationToken)
            : Task.CompletedTask;

    public Task AcceptedAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => CancelAsync(estimate, S["The client signed."], cancellationToken);

    public Task DeclinedAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => CancelAsync(estimate, S["The client declined."], cancellationToken);

    public Task ExpiredAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => CancelAsync(estimate, S["The proposal expired."], cancellationToken);

    public Task CanceledAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => CancelAsync(estimate, S["The proposal was withdrawn."], cancellationToken);

    private Task CancelAsync(Estimate estimate, string reason, CancellationToken cancellationToken)
        => estimate.GetProposalOffer() is null
            ? Task.CompletedTask
            : _followUps.CancelAsync(ProposalsConstants.FollowUpKind, ProposalSignatures.OwnerOf(estimate.ItemId), reason, cancellationToken);
}
