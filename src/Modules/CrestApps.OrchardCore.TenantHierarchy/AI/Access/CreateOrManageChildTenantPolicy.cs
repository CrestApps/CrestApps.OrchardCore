using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.TenantHierarchy.AI.Access;

/// <summary>
/// Checks the permission of the tools that do two actions of the child tenants page. Creating a child tenant and
/// discarding a failed setup need the permission to create child tenants. Changing one, and dismissing the entry of one
/// the platform removed or moved, need the permission to manage them.
/// </summary>
internal sealed class CreateOrManageChildTenantPolicy : AIToolPermissionPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CreateOrManageChildTenantPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public CreateOrManageChildTenantPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => TenantHierarchyPermissions.CreateChildTenants;

    /// <summary>
    /// Determines whether a user may pick the tool: they hold one of the two permissions.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return await AuthorizationService.AuthorizeAsync(user, TenantHierarchyPermissions.CreateChildTenants) ||
            await AuthorizationService.AuthorizeAsync(user, TenantHierarchyPermissions.ManageChildTenants);
    }

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var entryId = TenantHierarchyAIToolBase.ReadString(context.Arguments, "entryId");

        return context.ToolName == SaveChildTenantTool.TheName
            ? await AuthorizeSaveAsync(context.User, isNew: entryId is null)
            : await AuthorizeDiscardAsync(context, entryId);
    }

    private async Task<AIToolAccessDecision> AuthorizeSaveAsync(ClaimsPrincipal user, bool isNew)
    {
        if (isNew)
        {
            return await AuthorizationService.AuthorizeAsync(user, TenantHierarchyPermissions.CreateChildTenants)
                ? AIToolAccessDecision.Allow()
                : AIToolAccessDecision.Refuse("The current user may not create child tenants. Give entryId to change an existing one.");
        }

        return await AuthorizationService.AuthorizeAsync(user, TenantHierarchyPermissions.ManageChildTenants)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse("The current user may not change child tenants.");
    }

    private async Task<AIToolAccessDecision> AuthorizeDiscardAsync(AIToolAccessContext context, string entryId)
    {
        if (entryId is null)
        {
            return AIToolAccessDecision.Refuse("The entryId argument is required. Use listChildTenants to find it.");
        }

        var info = await TenantHierarchyAIToolBase.FindChildAsync(context.Services, entryId, includeChangedByPlatform: true);

        var isAllowed = info switch
        {
            null => false,
            { Entry.Status: ChildTenantStatus.Failed } => await AuthorizationService.AuthorizeAsync(context.User, TenantHierarchyPermissions.CreateChildTenants),
            { State: ChildTenantRuntimeState.ChangedByPlatform } => await AuthorizationService.AuthorizeAsync(context.User, TenantHierarchyPermissions.ManageChildTenants),

            // The tool does nothing to any other child tenant and says why.
            _ => await CanOfferAsync(context.User),
        };

        return isAllowed
            ? AIToolAccessDecision.Allow(info)
            : AIToolAccessDecision.Refuse($"The current user may not discard a child tenant with the entry ID '{entryId}'. Use listChildTenants to find the right one.");
    }
}
