using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.SiteResources;
using CrestApps.OrchardCore.ThemeDesigner;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign.Access;

/// <summary>
/// Checks that the caller may add both what a starter design consists of: front-end templates and a stylesheet. Values that
/// can't be used are for the tool to explain. A refusal here would tell the model that the person has no access: the check
/// made before a person is asked to approve a call answers every refusal with the same sentence.
/// </summary>
internal sealed class ApplyStarterDesignPolicy : AIToolPermissionPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ApplyStarterDesignPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public ApplyStarterDesignPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => ThemeDesignerPermissions.ManageTemplates;

    /// <inheritdoc/>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
        => await ThemeDesignTool.CanManageTemplatesAsync(AuthorizationService, user, ThemeDesignScope.Site) &&
            await AuthorizationService.AuthorizeAsync(user, SiteResourcesPermissions.ManageSiteResources);

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        return await CanOfferAsync(context.User)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse("The current user may not change both the front-end templates and the stylesheets.");
    }
}
