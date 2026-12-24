using System.Security.Claims;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.FollowUps.Core.Services;

/// <summary>
/// Who may see and change the follow-ups of a record: someone with the follow-ups permission who may also read the
/// record's internal timeline, as the module that keeps the record answers it
/// (<see cref="ITimelineAccessProvider"/>). Nobody sees the follow-ups of a kind of record without a provider. When the
/// record was deleted nobody can be allowed to read it anymore, so whoever may manage follow-ups sees and cancels them.
/// </summary>
public sealed class FollowUpAccess
{
    private readonly IAuthorizationService _authorizationService;
    private readonly ITimelineAccessService _timelines;
    private readonly FollowUpRecords _records;

    /// <summary>
    /// Initializes a new instance of the <see cref="FollowUpAccess"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="timelines">Who may read the timeline of which record.</param>
    /// <param name="records">Tells which records were deleted.</param>
    public FollowUpAccess(IAuthorizationService authorizationService, ITimelineAccessService timelines, FollowUpRecords records)
    {
        _authorizationService = authorizationService;
        _timelines = timelines;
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
        => (await _authorizationService.AuthorizeAsync(user, FollowUpsPermissions.ViewFollowUps)
                && await _timelines.CanViewAsync(user, subject, TimelineVisibility.Internal, cancellationToken))
            || await CanCancelAsync(user, subject, cancellationToken);

    /// <summary>
    /// Gets whether a user may cancel the follow-ups of a record, also when it was deleted.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="subject">The record.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Whether they may.</returns>
    public async Task<bool> CanCancelAsync(ClaimsPrincipal user, RecordRef subject, CancellationToken cancellationToken = default)
        => await _authorizationService.AuthorizeAsync(user, FollowUpsPermissions.ManageFollowUps)
            && (await _timelines.CanViewAsync(user, subject, TimelineVisibility.Internal, cancellationToken)
                || await _records.IsDeletedAsync(subject, cancellationToken));

    /// <summary>
    /// Gets whether a user may pause and resume the follow-ups of a record.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="subject">The record.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Whether they may.</returns>
    public async Task<bool> CanManageAsync(ClaimsPrincipal user, RecordRef subject, CancellationToken cancellationToken = default)
        => await _authorizationService.AuthorizeAsync(user, FollowUpsPermissions.ManageFollowUps)
            && await _timelines.CanViewAsync(user, subject, TimelineVisibility.Internal, cancellationToken);

    /// <summary>
    /// Gets the records, among many, whose follow-ups a user may see.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="subjects">The records.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The records.</returns>
    public async Task<IReadOnlySet<RecordRef>> GetVisibleAsync(ClaimsPrincipal user, IReadOnlyCollection<RecordRef> subjects, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subjects);

        if (!await _authorizationService.AuthorizeAsync(user, FollowUpsPermissions.ViewFollowUps))
        {
            return new HashSet<RecordRef>();
        }

        var visible = await _timelines.GetVisibleAsync(user, subjects, TimelineVisibility.Internal, cancellationToken);
        var others = subjects.Where(subject => !visible.Contains(subject)).ToList();

        if (others.Count == 0 || !await _authorizationService.AuthorizeAsync(user, FollowUpsPermissions.ManageFollowUps))
        {
            return visible;
        }

        return visible.Union(await _records.GetDeletedAsync(others, cancellationToken)).ToHashSet();
    }
}
