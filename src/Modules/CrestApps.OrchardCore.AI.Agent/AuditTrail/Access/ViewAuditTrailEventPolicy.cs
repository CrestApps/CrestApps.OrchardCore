using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.AuditTrail;
using OrchardCore.AuditTrail.Models;
using OrchardCore.AuditTrail.Services;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.AuditTrail.Access;

/// <summary>
/// Checks the permission to view the audit trail. An event about a user holds a snapshot of that user, so it also needs
/// the permission to view the events of users, or of the caller's own account.
/// </summary>
internal sealed class ViewAuditTrailEventPolicy : AIToolRecordPolicy<AuditTrailEvent>
{
    private readonly IAuditTrailManager _auditTrailManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="ViewAuditTrailEventPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="auditTrailManager">The audit trail manager.</param>
    public ViewAuditTrailEventPolicy(
        IAuthorizationService authorizationService,
        IAuditTrailManager auditTrailManager)
        : base(authorizationService)
    {
        _auditTrailManager = auditTrailManager;
    }

    private const string UserEventData = "AuditTrailUserEvent";

    /// <inheritdoc/>
    public override Permission Permission => AuditTrailPermissions.ViewAuditTrail;

    /// <inheritdoc/>
    protected override async ValueTask<AuditTrailEvent> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        return context.Arguments.TryGetFirstString("eventId", out var eventId)
            ? await _auditTrailManager.GetEventAsync(eventId.Trim())
            : null;
    }

    /// <inheritdoc/>
    protected override async Task<bool> IsAuthorizedAsync(AIToolAccessContext context, AuditTrailEvent record)
    {
        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return false;
        }

        if (record.Properties?[UserEventData] is not JsonObject userEvent)
        {
            return true;
        }

        var userId = userEvent["UserId"]?.ToString();
        var isOwn = !string.IsNullOrEmpty(userId) && string.Equals(userId, context.User.FindFirstValue(ClaimTypes.NameIdentifier), StringComparison.OrdinalIgnoreCase);

        return await AuthorizationService.AuthorizeAsync(context.User, isOwn
            ? OrchardCorePermissions.ViewOwnUserAuditTrailEvents
            : OrchardCorePermissions.ViewUserAuditTrailEvents);
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return context.Arguments.TryGetFirstString("eventId", out var eventId)
            ? $"The current user may see no audit trail event with the ID '{eventId}'. Use listAuditTrailEvents to find the right one."
            : "The eventId argument is required.";
    }
}
