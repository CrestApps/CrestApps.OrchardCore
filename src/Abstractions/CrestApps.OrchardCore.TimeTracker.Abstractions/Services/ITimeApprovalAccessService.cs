using System.Security.Claims;
using CrestApps.OrchardCore.TimeTracker.Models;

namespace CrestApps.OrchardCore.TimeTracker.Services;

/// <summary>
/// Who may see and act on whose time approvals: everyone's with <c>ViewTimeEntries</c>, else one's own and, with
/// <c>ApproveTime</c>, those of the people one manages. Every list, data set and page of time approvals goes through it.
/// </summary>
public interface ITimeApprovalAccessService
{
    /// <summary>
    /// Gets which approvals a person may see.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The scope, or <see langword="null"/> when they may see none.</returns>
    Task<TimeApprovalScope> GetScopeAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets whether a person may see an approval.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="approval">The approval.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when they may.</returns>
    Task<bool> CanViewAsync(ClaimsPrincipal user, TimeApproval approval, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets whether a person may approve, recall or post an approval: they approve time and manage its person.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="approval">The approval.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when they may.</returns>
    Task<bool> CanManageAsync(ClaimsPrincipal user, TimeApproval approval, CancellationToken cancellationToken = default);
}
