using System.Security.Claims;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// Lets those who may see estimates see what happened around them, such as the follow-ups of a proposal.
/// </summary>
internal sealed class EstimateTimelineAccess : ITimelineAccessProvider
{
    private readonly IAuthorizationService _authorizationService;

    public EstimateTimelineAccess(IAuthorizationService authorizationService)
    {
        _authorizationService = authorizationService;
    }

    public string SubjectKind => InvoicingConstants.EstimateReferenceType;

    public async Task<bool> CanViewAsync(ClaimsPrincipal user, RecordRef subject, TimelineVisibility visibility, CancellationToken cancellationToken = default)
        => user is not null && subject.Kind == SubjectKind && await _authorizationService.AuthorizeAsync(user, InvoicingPermissions.ViewEstimates);

    public async Task<bool> CanAddAsync(ClaimsPrincipal user, RecordRef subject, string kind, TimelineVisibility visibility, CancellationToken cancellationToken = default)
        => user is not null && subject.Kind == SubjectKind && await _authorizationService.AuthorizeAsync(user, InvoicingPermissions.ManageEstimates);
}
