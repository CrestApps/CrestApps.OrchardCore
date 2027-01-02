using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Agent.ThemeDesign;
using CrestApps.OrchardCore.AI.Agent.ThemeDesign.Access;
using CrestApps.OrchardCore.SiteResources;
using CrestApps.OrchardCore.Tests.DataConnectors;
using CrestApps.OrchardCore.ThemeDesigner;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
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

    // Whatever a policy refuses, the model reads that the person has no access. A value that is wrong is for the tool to
    // explain, or the model gives up on the design.
    [Fact]
    public async Task ApplyStarterDesign_NeedsBothPermissions_AndLeavesAWrongValueToTheTool()
    {
        // Arrange
        var policy = new ApplyStarterDesignPolicy(new PermissionClaimsAuthorizationService());
        var everything = User(ThemeDesignerPermissions.ManageTemplates, LiquidPermissions.ManageLiquidTemplates, SiteResourcesPermissions.ManageSiteResources);

        // Act
        var wrongValue = await DecideAsync(everything);
        var noStylesheets = await DecideAsync(User(ThemeDesignerPermissions.ManageTemplates, LiquidPermissions.ManageLiquidTemplates));

        // Assert
        Assert.True(wrongValue.IsAllowed);
        Assert.False(noStylesheets.IsAllowed);

        async Task<AIToolAccessDecision> DecideAsync(ClaimsPrincipal user)
        {
            var subject = AIToolAccessSubject.Create(AIToolAccessSubjectType.CodeTool, ApplyStarterDesignTool.TheName, null, null, AIToolKind.Security, false);
            var arguments = new AIFunctionArguments { ["design"] = "hearth", ["newProfile"] = "Cafe", ["values"] = """{ "accent": "red" }""" };

            return await policy.AuthorizeAsync(new AIToolAccessContext(subject, AIToolCaller.FromPrincipal(user), arguments, new ServiceCollection().BuildServiceProvider()), TestContext.Current.CancellationToken);
        }
    }

    private static ClaimsPrincipal User(params Permission[] permissions)
        => new(new ClaimsIdentity(permissions.Select(permission => new Claim(Permission.ClaimType, permission.Name)), "Test"));
}
