using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.SiteResources;
using CrestApps.OrchardCore.ThemeDesigner;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign.Access;

/// <summary>
/// Checks that the caller may change some part of the theme: the front-end templates, the admin templates or the site's
/// stylesheets and scripts. The profile checks the permission of each item it changes and publishes.
/// </summary>
internal sealed class DesignThemePolicy : AIToolPermissionPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DesignThemePolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public DesignThemePolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => ThemeDesignerPermissions.ManageTemplates;

    /// <inheritdoc/>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return await AuthorizationService.AuthorizeAsync(user, Permission) ||
            await AuthorizationService.AuthorizeAsync(user, ThemeDesignerPermissions.ManageAdminTemplates) ||
            await AuthorizationService.AuthorizeAsync(user, SiteResourcesPermissions.ManageSiteResources);
    }

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        return await CanOfferAsync(context.User)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse();
    }
}
