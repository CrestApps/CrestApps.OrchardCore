using System.Security.Claims;
using CrestApps.OrchardCore.AI.Agent.ThemeDesign.Access;
using CrestApps.OrchardCore.SiteResources;
using CrestApps.OrchardCore.Tests.DataConnectors;
using CrestApps.OrchardCore.ThemeDesigner;
using OrchardCore.Security.Permissions;
using LiquidPermissions = OrchardCore.Liquid.Permissions;

namespace CrestApps.OrchardCore.Tests.Agent.ThemeDesign;

/// <summary>
/// The theme design tools ask for the permissions that changing a profile asks for, so a tool that would only be refused is not
/// offered.
/// </summary>
public sealed class ThemeDesignPolicyTests
{
    [Fact]
    public async Task CanOfferAsync_ATemplatePermissionWithoutTheOneForLiquid_OffersNoTemplateTool()
    {
        // Arrange
        var authorizationService = new PermissionClaimsAuthorizationService();
        var withoutLiquid = User(ThemeDesignerPermissions.ManageTemplates, ThemeDesignerPermissions.ManageAdminTemplates);
        var withLiquid = User(ThemeDesignerPermissions.ManageTemplates, LiquidPermissions.ManageLiquidTemplates);
        var resourcesOnly = User(SiteResourcesPermissions.ManageSiteResources);

        // Act & Assert
        Assert.False(await new ManageThemeTemplatesPolicy(authorizationService).CanOfferAsync(withoutLiquid));
        Assert.True(await new ManageThemeTemplatesPolicy(authorizationService).CanOfferAsync(withLiquid));
        Assert.False(await new DesignThemePolicy(authorizationService).CanOfferAsync(withoutLiquid));
        Assert.True(await new DesignThemePolicy(authorizationService).CanOfferAsync(withLiquid));
        Assert.True(await new DesignThemePolicy(authorizationService).CanOfferAsync(resourcesOnly));
    }

    private static ClaimsPrincipal User(params Permission[] permissions)
        => new(new ClaimsIdentity(permissions.Select(permission => new Claim(Permission.ClaimType, permission.Name)), "Test"));
}
