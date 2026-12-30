using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Agent.ThemeDesign;
using CrestApps.OrchardCore.AI.Agent.ThemeDesign.Access;
using CrestApps.OrchardCore.SiteResources;
using CrestApps.OrchardCore.Tests.DataConnectors;
using CrestApps.OrchardCore.ThemeDesigner;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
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

    [Fact]
    public async Task ApplyStarterDesign_WithAValueThatIsWrong_IsRefusedBeforeAPersonIsAsked()
    {
        // Arrange
        var profiles = new Mock<IThemeProfileManager>();
        profiles.Setup(manager => manager.ListAsync()).ReturnsAsync([]);
        var designs = new Mock<IThemeStarterDesignManager>();
        designs.Setup(manager => manager.PlanAsync(It.IsAny<ThemeStarterDesignRequest>()))
            .ReturnsAsync((ThemeStarterDesignRequest request) => new ThemeStarterDesignPlan { Errors = request.Settings.Values.ContainsValue("red") ? ["accent takes a color."] : [] });
        var policy = new ApplyStarterDesignPolicy(new PermissionClaimsAuthorizationService(), profiles.Object, designs.Object);
        var everything = User(ThemeDesignerPermissions.ManageTemplates, LiquidPermissions.ManageLiquidTemplates, SiteResourcesPermissions.ManageSiteResources);

        // Act
        var good = await DecideAsync(everything, new() { ["design"] = "hearth", ["newProfile"] = "Cafe", ["values"] = """{ "accent": "#7a1f1f" }""" });
        var wrongValue = await DecideAsync(everything, new() { ["design"] = "hearth", ["newProfile"] = "Cafe", ["values"] = """{ "accent": "red" }""" });
        var wrongSections = await DecideAsync(everything, new() { ["design"] = "hearth", ["newProfile"] = "Cafe", ["sections"] = """[{ "heading": "No type" }]""" });
        var noStylesheets = await DecideAsync(User(ThemeDesignerPermissions.ManageTemplates, LiquidPermissions.ManageLiquidTemplates), new() { ["design"] = "hearth", ["newProfile"] = "Cafe" });

        // Assert
        Assert.True(good.IsAllowed);
        Assert.False(wrongValue.IsAllowed);
        Assert.Contains("accent takes a color.", wrongValue.Reason);
        Assert.False(wrongSections.IsAllowed);
        Assert.Contains("contentType", wrongSections.Reason);
        Assert.False(noStylesheets.IsAllowed);
        designs.Verify(manager => manager.ApplyAsync(It.IsAny<ThemeStarterDesignRequest>()), Times.Never);

        async Task<AIToolAccessDecision> DecideAsync(ClaimsPrincipal user, Dictionary<string, object> arguments)
        {
            var subject = AIToolAccessSubject.Create(AIToolAccessSubjectType.CodeTool, ApplyStarterDesignTool.TheName, null, null, AIToolKind.Security, false);

            return await policy.AuthorizeAsync(new AIToolAccessContext(subject, AIToolCaller.FromPrincipal(user), new AIFunctionArguments(arguments), new ServiceCollection().BuildServiceProvider()), TestContext.Current.CancellationToken);
        }
    }

    private static ClaimsPrincipal User(params Permission[] permissions)
        => new(new ClaimsIdentity(permissions.Select(permission => new Claim(Permission.ClaimType, permission.Name)), "Test"));
}
