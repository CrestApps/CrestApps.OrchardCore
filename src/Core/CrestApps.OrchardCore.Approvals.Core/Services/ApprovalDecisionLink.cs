using CrestApps.OrchardCore.Approvals.Models;

namespace CrestApps.OrchardCore.Approvals.Core.Services;

/// <summary>
/// What a decision link says: which request, for whom, which decision, at which stage, and its own id.
/// </summary>
/// <param name="RequestId">The request.</param>
/// <param name="UserId">The approver the link was made for.</param>
/// <param name="Kind">The decision.</param>
/// <param name="Stage">The stage it was made at.</param>
/// <param name="LinkId">The link's id; each link decides once.</param>
public sealed record ApprovalDecisionLink(string RequestId, string UserId, ApprovalDecisionKind Kind, int Stage, string LinkId);
