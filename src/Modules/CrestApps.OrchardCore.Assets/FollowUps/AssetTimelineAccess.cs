using System.Security.Claims;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.Assets.FollowUps;

/// <summary>
/// Says who sees what is kept about an asset, such as its follow-ups: the people who may view assets. Assets have no
/// comments or notes, so nobody adds one.
/// </summary>
internal sealed class AssetTimelineAccess : ITimelineAccessProvider
{
    private readonly IAuthorizationService _authorizationService;

    public AssetTimelineAccess(IAuthorizationService authorizationService)
    {
        _authorizationService = authorizationService;
    }

    public string SubjectKind => AssetsConstants.RecordKind;

    public Task<bool> CanViewAsync(ClaimsPrincipal user, RecordRef subject, TimelineVisibility visibility, CancellationToken cancellationToken = default)
        => _authorizationService.AuthorizeAsync(user, AssetsPermissions.ViewAssets);

    public Task<bool> CanAddAsync(ClaimsPrincipal user, RecordRef subject, string kind, TimelineVisibility visibility, CancellationToken cancellationToken = default)
        => Task.FromResult(false);
}

/// <summary>
/// Says who sees what is kept about a software license, such as its follow-ups: the people who may view assets.
/// </summary>
internal sealed class SoftwareLicenseTimelineAccess : ITimelineAccessProvider
{
    private readonly IAuthorizationService _authorizationService;

    public SoftwareLicenseTimelineAccess(IAuthorizationService authorizationService)
    {
        _authorizationService = authorizationService;
    }

    public string SubjectKind => AssetsConstants.SoftwareLicenseRecordKind;

    public Task<bool> CanViewAsync(ClaimsPrincipal user, RecordRef subject, TimelineVisibility visibility, CancellationToken cancellationToken = default)
        => _authorizationService.AuthorizeAsync(user, AssetsPermissions.ViewAssets);

    public Task<bool> CanAddAsync(ClaimsPrincipal user, RecordRef subject, string kind, TimelineVisibility visibility, CancellationToken cancellationToken = default)
        => Task.FromResult(false);
}
