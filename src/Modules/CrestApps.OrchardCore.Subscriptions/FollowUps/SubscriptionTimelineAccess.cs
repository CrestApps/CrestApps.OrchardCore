using System.Security.Claims;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.Subscriptions.FollowUps;

/// <summary>
/// Says who may see what was sent about a subscription: those who may manage subscriptions. Nobody writes on its timeline.
/// </summary>
internal sealed class SubscriptionTimelineAccess : ITimelineAccessProvider
{
    private readonly IAuthorizationService _authorizationService;

    public SubscriptionTimelineAccess(IAuthorizationService authorizationService)
    {
        _authorizationService = authorizationService;
    }

    public string SubjectKind => SubscriptionConstants.RecordKind;

    public Task<bool> CanViewAsync(ClaimsPrincipal user, RecordRef subject, TimelineVisibility visibility, CancellationToken cancellationToken = default)
        => _authorizationService.AuthorizeAsync(user, SubscriptionPermissions.ManageSubscriptions);

    public Task<bool> CanAddAsync(ClaimsPrincipal user, RecordRef subject, string kind, TimelineVisibility visibility, CancellationToken cancellationToken = default)
        => Task.FromResult(false);
}
