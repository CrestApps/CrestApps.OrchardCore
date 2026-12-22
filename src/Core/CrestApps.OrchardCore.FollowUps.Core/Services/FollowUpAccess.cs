using System.Security.Claims;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.FollowUps.Core.Services;

/// <summary>
/// Who may see and change the follow-ups of a record: someone with the follow-ups permission who may also read the
/// record's internal timeline, as the module that keeps the record answers it
/// (<see cref="ITimelineAccessProvider"/>). Nobody sees the follow-ups of a kind of record without a provider.
/// </summary>
public sealed class FollowUpAccess
{
    private readonly IAuthorizationService _authorizationService;
    private readonly ITimelineAccessService _records;

    /// <summary>
    /// Initializes a new instance of the <see cref="FollowUpAccess"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="records">Who may read the timeline of which record.</param>
    public FollowUpAccess(IAuthorizationService authorizationService, ITimelineAccessService records)
    {
        _authorizationService = authorizationService;
        _records = records;
    }

    /// <summary>
    /// Gets whether a user may see the follow-ups of a record.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="subject">The record.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Whether they may.</returns>
    public async Task<bool> CanViewAsync(ClaimsPrincipal user, RecordRef subject, CancellationToken cancellationToken = default)
        => await _authorizationService.AuthorizeAsync(user, FollowUpsPermissions.ViewFollowUps)
            && await _records.CanViewAsync(user, subject, TimelineVisibility.Internal, cancellationToken);

    /// <summary>
    /// Gets whether a user may pause, resume and cancel the follow-ups of a record.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="subject">The record.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Whether they may.</returns>
    public async Task<bool> CanManageAsync(ClaimsPrincipal user, RecordRef subject, CancellationToken cancellationToken = default)
        => await _authorizationService.AuthorizeAsync(user, FollowUpsPermissions.ManageFollowUps)
            && await _records.CanViewAsync(user, subject, TimelineVisibility.Internal, cancellationToken);

    /// <summary>
    /// Gets the records, among many, whose follow-ups a user may see.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="subjects">The records.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The records.</returns>
    public async Task<IReadOnlySet<RecordRef>> GetVisibleAsync(ClaimsPrincipal user, IReadOnlyCollection<RecordRef> subjects, CancellationToken cancellationToken = default)
        => await _authorizationService.AuthorizeAsync(user, FollowUpsPermissions.ViewFollowUps)
            ? await _records.GetVisibleAsync(user, subjects, TimelineVisibility.Internal, cancellationToken)
            : new HashSet<RecordRef>();
}
