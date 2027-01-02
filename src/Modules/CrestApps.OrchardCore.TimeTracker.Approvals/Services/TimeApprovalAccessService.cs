using System.Security.Claims;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Services;

/// <summary>
/// The scope of time approvals (R12): everyone's with <see cref="TimeTrackerPermissions.ViewTimeEntries"/>; else one's
/// own (with <see cref="TimeTrackerPermissions.SubmitTime"/> or <see cref="TimeTrackerPermissions.TrackOwnTime"/>) and
/// those of the people one manages through the reporting line, whom the approval policy names as approvers. A manager
/// may act on the time of the people they manage; with <see cref="TimeTrackerPermissions.ApproveTime"/> and
/// <c>ViewTimeEntries</c>, on anyone's.
/// </summary>
internal sealed class TimeApprovalAccessService : ITimeApprovalAccessService
{
    private readonly IAuthorizationService _authorizationService;
    private readonly IStaffMemberManager _staff;
    private readonly IStaffHierarchy _hierarchy;
    private readonly Dictionary<ClaimsPrincipal, TimeApprovalScope> _scopes = [];

    public TimeApprovalAccessService(IAuthorizationService authorizationService, IStaffMemberManager staff, IStaffHierarchy hierarchy)
    {
        _authorizationService = authorizationService;
        _staff = staff;
        _hierarchy = hierarchy;
    }

    public async Task<TimeApprovalScope> GetScopeAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        if (user?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        if (_scopes.TryGetValue(user, out var cached))
        {
            return cached;
        }

        TimeApprovalScope scope;

        if (await _authorizationService.AuthorizeAsync(user, TimeTrackerPermissions.ViewTimeEntries))
        {
            scope = TimeApprovalScope.Everyone;
        }
        else
        {
            var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
            var own = await _authorizationService.AuthorizeAsync(user, TimeTrackerPermissions.SubmitTime)
                || await _authorizationService.AuthorizeAsync(user, TimeTrackerPermissions.TrackOwnTime);
            var managed = await ManagedAsync(userId, cancellationToken);

            scope = !own && managed.Count == 0
                ? null
                : new TimeApprovalScope { UserIds = own && !string.IsNullOrEmpty(userId) ? [userId] : [], StaffMemberIds = managed };
        }

        _scopes[user] = scope;

        return scope;
    }

    public async Task<bool> CanViewAsync(ClaimsPrincipal user, TimeApproval approval, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(approval);

        return await GetScopeAsync(user, cancellationToken) is { } scope
            && (scope.All
                || scope.UserIds.Contains(approval.UserId, StringComparer.Ordinal)
                || (!string.IsNullOrEmpty(approval.StaffMemberId) && scope.StaffMemberIds.Contains(approval.StaffMemberId, StringComparer.Ordinal)));
    }

    public async Task<bool> CanManageAsync(ClaimsPrincipal user, TimeApproval approval, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(approval);

        if (user?.Identity?.IsAuthenticated != true)
        {
            return false;
        }

        if (await _authorizationService.AuthorizeAsync(user, TimeTrackerPermissions.ApproveTime)
            && await _authorizationService.AuthorizeAsync(user, TimeTrackerPermissions.ViewTimeEntries))
        {
            return true;
        }

        var managed = await ManagedAsync(user.FindFirstValue(ClaimTypes.NameIdentifier), cancellationToken);

        return !string.IsNullOrEmpty(approval.StaffMemberId) && managed.Contains(approval.StaffMemberId, StringComparer.Ordinal);
    }

    /// <summary>
    /// Gets whether a user manages the person of an approval through the reporting line.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="approval">The approval.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when they do.</returns>
    public async Task<bool> ManagesAsync(string userId, TimeApproval approval, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(approval);

        return !string.IsNullOrEmpty(approval.StaffMemberId)
            && (await ManagedAsync(userId, cancellationToken)).Contains(approval.StaffMemberId, StringComparer.Ordinal);
    }

    // The staff records of the people a person manages, directly or through their managers.
    private async Task<IReadOnlyCollection<string>> ManagedAsync(string userId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(userId) || await _staff.FindByUserIdAsync(userId, cancellationToken) is not { } self)
        {
            return [];
        }

        return [.. (await _hierarchy.GetReportsAsync(self.ItemId, includeIndirect: true, cancellationToken)).Select(report => report.ItemId)];
    }
}
