using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.ServiceLevels;
using CrestApps.OrchardCore.WorkOrders.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.WorkOrders.AI.Access;

/// <summary>
/// Checks who may read and change the work order settings, as the Work Order Settings pages do. Service levels are shared
/// Service Levels policies, so they also need the permission of the Service Levels page.
/// </summary>
internal sealed class WorkOrderSettingPolicy : AIToolPermissionPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WorkOrderSettingPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public WorkOrderSettingPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => WorkOrdersPermissions.ManageWorkOrderSettings;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Refuse();
        }

        var kind = WorkOrderSettingFields.ParseKind(WorkOrderToolSupport.Read(context.Arguments, "kind"));

        return kind != WorkOrderSettingKinds.ServiceLevels || await AuthorizationService.AuthorizeAsync(context.User, ServiceLevelsPermissions.ManageServiceLevelPolicies)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse("Work order service levels also need the permission to manage service level policies. The other kinds are types, checklists and sub-statuses.");
    }
}
