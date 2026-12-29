using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.ThemeDesigner;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign.Access;

/// <summary>
/// Checks the permissions to manage the templates of the side of the site a call names: the front end, or the admin when
/// its <c>scope</c> is <c>admin</c>, and to manage Liquid templates, which changing a profile asks for as well.
/// </summary>
internal sealed class ManageThemeTemplatesPolicy : AIToolPermissionPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ManageThemeTemplatesPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public ManageThemeTemplatesPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => ThemeDesignerPermissions.ManageTemplates;

    /// <inheritdoc/>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
        => await CanManageAsync(user, ThemeDesignScope.Site) || await CanManageAsync(user, ThemeDesignScope.Admin);

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var scope = ThemeDesignTool.GetScope(context.Arguments);

        return await CanManageAsync(context.User, scope)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse(scope == ThemeDesignScope.Admin
                ? "The current user may not manage the admin templates."
                : "The current user may not manage the front-end templates.");
    }

    private Task<bool> CanManageAsync(ClaimsPrincipal user, ThemeDesignScope scope)
        => ThemeDesignTool.CanManageTemplatesAsync(AuthorizationService, user, scope);
}
