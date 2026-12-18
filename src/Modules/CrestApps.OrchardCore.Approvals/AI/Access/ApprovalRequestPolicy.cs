using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Approvals.Core.Services;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.SourceAccess;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Admin;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Approvals.AI.Access;

/// <summary>
/// Checks what the Approval requests pages check: a request opens for who asked for it, who decides it, and who may view
/// requests and the records they are about. Listing every request needs the right to see all of them.
/// </summary>
internal sealed class ApprovalRequestPolicy : AIToolPermissionPolicy
{
    private readonly IApprovalRequestManager _requestManager;
    private readonly IApprovalTypeCatalog _types;
    private readonly ApprovalRequestAccess _requestAccess;
    private readonly ISourceAccessService _sourceAccess;

    /// <summary>
    /// Initializes a new instance of the <see cref="ApprovalRequestPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="requestManager">The manager of the approval requests.</param>
    /// <param name="types">The approval types.</param>
    /// <param name="requestAccess">The rule that tells who may see a request.</param>
    /// <param name="sourceAccess">The service that tells which records of a restricted kind a user may see.</param>
    public ApprovalRequestPolicy(
        IAuthorizationService authorizationService,
        IApprovalRequestManager requestManager,
        IApprovalTypeCatalog types,
        ApprovalRequestAccess requestAccess,
        ISourceAccessService sourceAccess)
        : base(authorizationService)
    {
        _requestManager = requestManager;
        _types = types;
        _requestAccess = requestAccess;
        _sourceAccess = sourceAccess;
    }

    /// <inheritdoc/>
    public override Permission Permission => AdminPermissions.AccessAdminPanel;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Refuse();
        }

        if (context.ToolName == ListApprovalRequestsTool.TheName)
        {
            return await MayListAsync(context, cancellationToken)
                ? AIToolAccessDecision.Allow()
                : AIToolAccessDecision.Refuse("The current user may not list all of these approval requests. Use the view waitingForMe or mine, or name a type whose requests they may all see.");
        }

        var requestId = ApprovalsAIToolBase.ReadString(context.Arguments, "requestId");

        if (requestId is null)
        {
            return AIToolAccessDecision.Refuse("The requestId argument is required.");
        }

        var level = context.ToolName == DecideApprovalRequestTool.TheName
            ? SourceAccessLevel.Manage
            : SourceAccessLevel.View;
        var request = await _requestManager.FindByIdAsync(requestId, cancellationToken);

        return request is not null && await _requestAccess.CanSeeAsync(request, context.User, level, cancellationToken)
            ? AIToolAccessDecision.Allow(request)
            : AIToolAccessDecision.Refuse($"The current user has no approval request with the ID '{requestId}' that they may do this with. Use listApprovalRequests to find the right one.");
    }

    // The waiting and mine views hold only the caller's own requests. Every other view holds all of them, or all of one
    // type, so nothing the caller may not see can be among them.
    private async Task<bool> MayListAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        var view = ApprovalsAIToolBase.ReadString(context.Arguments, "view") ?? ListApprovalRequestsTool.WaitingForMeView;

        if (string.Equals(view, ListApprovalRequestsTool.WaitingForMeView, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(view, ListApprovalRequestsTool.MineView, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!await AuthorizationService.AuthorizeAsync(context.User, ApprovalsPermissions.ViewApprovalRequests))
        {
            return false;
        }

        var allowed = await _sourceAccess.GetFilterAsync(context.User, SourceAccessLevel.View, cancellationToken);

        // The name of an approval type is the kind of record its requests are about.
        return allowed.IsUnrestricted ||
            (ApprovalsAIToolBase.ReadString(context.Arguments, "type") is { } typeName &&
                _types.Find(typeName) is { } type &&
                !allowed.RestrictedKinds.Contains(type.Name));
    }
}
