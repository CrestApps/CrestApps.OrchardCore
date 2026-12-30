using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.SiteResources;
using CrestApps.OrchardCore.ThemeDesigner;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign.Access;

/// <summary>
/// Checks that the caller may add both what a starter design consists of, front-end templates and a stylesheet, and that
/// its values can be used. A call that would change nothing is refused before a person is asked to approve it.
/// </summary>
internal sealed class ApplyStarterDesignPolicy : AIToolPermissionPolicy
{
    private readonly IThemeProfileManager _profileManager;
    private readonly IThemeStarterDesignManager _designManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="ApplyStarterDesignPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="profileManager">The service that manages the profiles.</param>
    /// <param name="designManager">The service that applies starter designs.</param>
    public ApplyStarterDesignPolicy(
        IAuthorizationService authorizationService,
        IThemeProfileManager profileManager,
        IThemeStarterDesignManager designManager)
        : base(authorizationService)
    {
        _profileManager = profileManager;
        _designManager = designManager;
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

        if (!await CanOfferAsync(context.User))
        {
            return AIToolAccessDecision.Refuse("The current user may not change both the front-end templates and the stylesheets.");
        }

        if (context.Arguments is null)
        {
            return AIToolAccessDecision.Allow();
        }

        var (request, error) = await StarterDesignArguments.ReadAsync(context.Arguments, _profileManager);

        if (request is null)
        {
            return AIToolAccessDecision.Refuse(error);
        }

        var plan = await _designManager.PlanAsync(request);

        return plan.Errors.Count == 0
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse(string.Join(" ", plan.Errors));
    }
}
