using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Omnichannel.Managements.AI.Access;

/// <summary>
/// Checks the permission of the admin page that deletes what a call names: a cadence, a subject action or an activity
/// load. A load that was already loaded also needs the permission to delete loaded ones.
/// </summary>
internal sealed class DeleteOmnichannelRecordPolicy : AIToolPermissionPolicy
{
    private static readonly Dictionary<string, Permission> _permissions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["cadence"] = OmnichannelConstants.Permissions.ManageCadences,
        ["subjectAction"] = OmnichannelConstants.Permissions.ManageSubjectFlows,
    };

    private readonly ICatalogManager<OmnichannelActivityBatch> _batchManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="DeleteOmnichannelRecordPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="batchManager">The manager of the activity loads.</param>
    public DeleteOmnichannelRecordPolicy(
        IAuthorizationService authorizationService,
        ICatalogManager<OmnichannelActivityBatch> batchManager)
        : base(authorizationService)
    {
        _batchManager = batchManager;
    }

    /// <inheritdoc/>
    public override Permission Permission => OmnichannelConstants.Permissions.ManageActivityBatches;

    /// <summary>
    /// Determines whether a user may pick the tool: they may delete at least one of the kinds.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        foreach (var permission in _permissions.Values.Append(Permission))
        {
            if (await AuthorizationService.AuthorizeAsync(user, permission))
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.ToolName == DeleteActivityBatchTool.TheName)
        {
            return await AuthorizeBatchAsync(context, cancellationToken);
        }

        var kind = AIModuleTools.ReadString(context.Arguments, "kind");

        if (kind is null || !_permissions.TryGetValue(kind, out var permission))
        {
            return AIToolAccessDecision.Refuse($"The kind argument must be one of {string.Join(", ", _permissions.Keys)}.");
        }

        return await AuthorizationService.AuthorizeAsync(context.User, permission)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse($"The current user may not delete records of the kind '{kind}'.");
    }

    private async Task<AIToolAccessDecision> AuthorizeBatchAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Refuse();
        }

        var id = AIModuleTools.ReadString(context.Arguments, "id");

        if (id is null)
        {
            return AIToolAccessDecision.Refuse("The id argument is required.");
        }

        var batch = await _batchManager.FindByIdAsync(id, cancellationToken);

        // A load that is being loaded now is let through: the tool says that it can't be removed yet.
        var isAllowed = batch is not null &&
            await ActivityBatchRules.GetDeleteRefusalAsync(AuthorizationService, context.User, batch) != ActivityBatchDeleteRefusal.LoadedNotAllowed;

        return isAllowed
            ? AIToolAccessDecision.Allow(batch)
            : AIToolAccessDecision.Refuse($"The current user may delete no activity load with the ID '{id}'. One that was already loaded needs the permission to delete loaded activity batches. Use listActivityBatches to find the right one.");
    }
}
