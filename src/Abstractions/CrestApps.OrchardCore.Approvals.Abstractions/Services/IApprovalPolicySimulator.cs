using System.Security.Claims;
using CrestApps.OrchardCore.Approvals.Models;

namespace CrestApps.OrchardCore.Approvals.Services;

/// <summary>
/// Answers "which policy and which approvers would this request get?" without making it: nothing is stored, no
/// handler runs and nobody is told.
/// </summary>
public interface IApprovalPolicySimulator
{
    /// <summary>
    /// Simulates a request.
    /// </summary>
    /// <param name="submission">What would be asked, as for <see cref="IApprovalService.RequestAsync"/>.</param>
    /// <param name="requester">Who would ask, or <see langword="null"/> for a workflow.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The policy and the approvers of each stage, or why no request could be made.</returns>
    Task<ApprovalSimulation> SimulateAsync(ApprovalSubmission submission, ClaimsPrincipal requester, CancellationToken cancellationToken = default);
}
