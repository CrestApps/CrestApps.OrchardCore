using System.Security.Claims;
using CrestApps.OrchardCore.SiteResources;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.Environment.Shell.Descriptor.Models;
using OrchardCore.Security.Permissions;
using LiquidPermissions = OrchardCore.Liquid.Permissions;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// What the signed-in user may change. A template needs the permission of its side of the site and the one to manage
/// Liquid templates, as on Orchard Core's own templates pages, so nobody can publish what they couldn't change by hand.
/// </summary>
internal sealed class ThemeDesignAccess
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly ShellDescriptor _shellDescriptor;

    internal readonly IStringLocalizer S;

    public ThemeDesignAccess(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        ShellDescriptor shellDescriptor,
        IStringLocalizer<ThemeDesignAccess> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _shellDescriptor = shellDescriptor;
        S = stringLocalizer;
    }

    private ClaimsPrincipal User
        => _httpContextAccessor.HttpContext?.User;

    /// <summary>
    /// Gets the id of the signed-in user.
    /// </summary>
    public string UserId
        => User?.FindFirstValue(ClaimTypes.NameIdentifier);

    /// <summary>
    /// Gets the name of the signed-in user.
    /// </summary>
    public string UserName
        => User?.Identity?.Name;

    /// <summary>
    /// Gets whether the Admin Templates feature is on. Without it, no admin template is used.
    /// </summary>
    public bool IsAdminTemplatesEnabled
        => _shellDescriptor.Features.Any(feature => feature.Id == OrchardCoreFeatureIds.AdminTemplates);

    /// <summary>
    /// Gets whether the user may change items of a kind.
    /// </summary>
    /// <param name="kind">The kind of item.</param>
    public async Task<bool> CanManageAsync(ThemeDesignChangeKind kind)
        => kind switch
        {
            ThemeDesignChangeKind.SiteResource => await CanAsync(SiteResourcesPermissions.ManageSiteResources),
            ThemeDesignChangeKind.AdminTemplate => await CanAsync(ThemeDesignerPermissions.ManageAdminTemplates) && await CanAsync(LiquidPermissions.ManageLiquidTemplates),
            _ => await CanAsync(ThemeDesignerPermissions.ManageTemplates) && await CanAsync(LiquidPermissions.ManageLiquidTemplates),
        };

    /// <summary>
    /// Gets whether the user may change items of any kind.
    /// </summary>
    public async Task<bool> CanDesignAsync()
        => await CanManageAsync(ThemeDesignChangeKind.SiteTemplate) ||
            await CanManageAsync(ThemeDesignChangeKind.AdminTemplate) ||
            await CanManageAsync(ThemeDesignChangeKind.SiteResource);

    /// <summary>
    /// Gets why the user can't change items of a kind now, or <see langword="null"/> when they can.
    /// </summary>
    /// <param name="kind">The kind of item.</param>
    public async Task<string> GetRefusalAsync(ThemeDesignChangeKind kind)
    {
        if (string.IsNullOrEmpty(UserId))
        {
            return S["Sign in to change how the site looks."];
        }

        if (kind == ThemeDesignChangeKind.AdminTemplate && !IsAdminTemplatesEnabled)
        {
            return S["Admin templates are off. Enable the Admin Templates feature first."];
        }

        if (await CanManageAsync(kind))
        {
            return null;
        }

        return kind switch
        {
            ThemeDesignChangeKind.SiteResource => S["You aren't allowed to manage the site's stylesheets and scripts."],
            ThemeDesignChangeKind.AdminTemplate => S["You aren't allowed to manage the admin templates."],
            _ => S["You aren't allowed to manage the front-end templates."],
        };
    }

    private async Task<bool> CanAsync(Permission permission)
        => User is { } user && !string.IsNullOrEmpty(UserId) && await _authorizationService.AuthorizeAsync(user, permission);
}
