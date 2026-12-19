using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using CrestApps.OrchardCore.AI.Tools.Drivers;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// The "Who may use it" card of a tool instance stores the rule within what the instance's source requires, and
/// refuses what CrestApps.Core's catalog validation refuses.
/// </summary>
public sealed class AIToolInstanceAccessDisplayDriverTests
{
    private const string _httpSource = "http-test";
    private const string _searchSource = "search-test";

    private static readonly Permission _manageOrders = new("ManageTestOrders", "Manage orders");
    private static readonly Permission _manageRefunds = new("ManageTestRefunds", "Manage refunds");

    [Fact]
    public async Task UpdateAsync_Anyone_OnASourceThatDoesNotAllowIt_IsRefused()
    {
        // Arrange
        var instance = new AIToolInstance { ItemId = "i1", Name = "orders", Source = _httpSource };
        var context = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.Anyone, Kind = AIToolKind.External });

        // Act
        await CreateDriver().UpdateAsync(instance, context);

        // Assert
        Assert.False(context.Updater.ModelState.IsValid);
    }

    [Fact]
    public async Task UpdateAsync_Anyone_OnASourceThatAllowsIt_IsSaved()
    {
        // Arrange
        var instance = new AIToolInstance { ItemId = "i1", Name = "docs", Source = _searchSource };
        var context = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.Anyone, Kind = AIToolKind.Read, ExposeToMcp = true });

        // Act
        await CreateDriver().UpdateAsync(instance, context);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        var access = instance.GetOrCreate<AIToolInstanceAccessMetadata>();
        Assert.Equal(AIToolCallers.Anyone, access.Callers);
        Assert.True(access.ExposeToMcp);
        Assert.False(access.ExposeToWebMcp);
    }

    [Fact]
    public async Task UpdateAsync_Anyone_OnADestructiveInstance_IsRefusedEvenWhenTheSourceAllowsAnyone()
    {
        // Arrange
        var instance = new AIToolInstance { ItemId = "i1", Name = "docs", Source = _searchSource };
        var context = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.Anyone, Kind = AIToolKind.Destructive });

        // Act
        await CreateDriver().UpdateAsync(instance, context);

        // Assert
        Assert.False(context.Updater.ModelState.IsValid);
    }

    [Fact]
    public async Task UpdateAsync_AKindBelowTheSourcesMinimum_IsRaisedToIt()
    {
        // Arrange
        var instance = new AIToolInstance { ItemId = "i1", Name = "orders", Source = _httpSource };
        var context = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.SignedInUsers, Kind = AIToolKind.Read });

        // Act
        await CreateDriver().UpdateAsync(instance, context);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.Equal(AIToolKind.External, instance.GetOrCreate<AIToolInstanceAccessMetadata>().Kind);
    }

    [Fact]
    public async Task UpdateAsync_PermissionsTheEditorDoesNotHold_AreRefused()
    {
        // Arrange
        var instance = new AIToolInstance { ItemId = "i1", Name = "orders", Source = _httpSource };
        var context = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel
        {
            Callers = AIToolCallers.Permissions,
            Permissions = [_manageRefunds.Name],
            Kind = AIToolKind.External,
        });

        // Act
        await CreateDriver(held: _manageOrders.Name).UpdateAsync(instance, context);

        // Assert
        Assert.False(context.Updater.ModelState.IsValid);
    }

    [Fact]
    public async Task UpdateAsync_UnknownPermissionsOrNone_AreRefused()
    {
        // Arrange
        var unknown = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.Permissions, Permissions = ["NoSuchPermission"], Kind = AIToolKind.External });
        var none = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.Permissions, Permissions = [], Kind = AIToolKind.External });

        // Act
        await CreateDriver(held: "*").UpdateAsync(new AIToolInstance { ItemId = "i1", Name = "a", Source = _httpSource }, unknown);
        await CreateDriver(held: "*").UpdateAsync(new AIToolInstance { ItemId = "i2", Name = "b", Source = _httpSource }, none);

        // Assert
        Assert.False(unknown.Updater.ModelState.IsValid);
        Assert.False(none.Updater.ModelState.IsValid);
    }

    [Fact]
    public async Task UpdateAsync_AHeldPermission_IsSaved()
    {
        // Arrange
        var instance = new AIToolInstance { ItemId = "i1", Name = "orders", Source = _httpSource };
        var context = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel
        {
            Callers = AIToolCallers.Permissions,
            Permissions = [_manageOrders.Name, _manageOrders.Name],
            Kind = AIToolKind.External,
            RequiresApproval = true,
        });

        // Act
        await CreateDriver(held: _manageOrders.Name).UpdateAsync(instance, context);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        var access = instance.GetOrCreate<AIToolInstanceAccessMetadata>();
        Assert.Equal(AIToolCallers.Permissions, access.Callers);
        Assert.Equal([_manageOrders.Name], access.Permissions);
        Assert.True(access.RequiresApproval);
    }

    [Fact]
    public async Task Edit_ShowsTheSourcesMinimumKind_AndHidesAnyoneWhereItIsNotAllowed()
    {
        // Arrange
        var instance = new AIToolInstance { ItemId = "i1", Name = "orders", Source = _httpSource };

        // Act
        var model = Assert.Single(await DisplayResultModels.BuildAsync<AIToolAccessRuleViewModel>(CreateDriver().Edit(instance, null)));

        // Assert
        Assert.Equal(AIToolKind.External, model.MinimumKind);
        Assert.Equal(AIToolKind.External, model.Kind);
        Assert.DoesNotContain(AIToolKind.Read, model.KindOptions);
        Assert.DoesNotContain(AIToolKind.Write, model.KindOptions);
        Assert.False(model.AllowsAnyone);
        Assert.Equal(AIToolCallers.Default, model.Callers);
        Assert.Equal("AccessAITool_orders", model.DefaultPermissionName);
    }

    private static AIToolInstanceAccessDisplayDriver CreateDriver(string held = null)
    {
        var options = new AIOptions();
        options.AddToolInstanceSource(_httpSource, entry => entry.Access = new AIToolInstanceSourceAccess { MinimumKind = AIToolKind.External });
        options.AddToolInstanceSource(_searchSource, entry => entry.Access = new AIToolInstanceSourceAccess { MinimumKind = AIToolKind.Read, AllowsAnyone = true });

        var permissionService = new Mock<IPermissionService>();
        permissionService.Setup(service => service.GetPermissionsAsync()).ReturnsAsync([_manageOrders, _manageRefunds]);
        permissionService.Setup(service => service.FindByNameAsync(_manageOrders.Name)).ReturnsAsync(_manageOrders);
        permissionService.Setup(service => service.FindByNameAsync(_manageRefunds.Name)).ReturnsAsync(_manageRefunds);

        var authorizationService = new Mock<IAuthorizationService>();
        authorizationService
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal _, object _, IEnumerable<IAuthorizationRequirement> requirements) =>
                requirements.OfType<PermissionRequirement>().Any(requirement => held == "*" || requirement.Permission.Name == held)
                    ? AuthorizationResult.Success()
                    : AuthorizationResult.Failed());

        var httpContextAccessor = new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity("test")) },
        };

        var ruleEditor = new AIToolAccessRuleEditor(
            permissionService.Object,
            authorizationService.Object,
            httpContextAccessor,
            new PassThroughStringLocalizer<AIToolAccessRuleEditor>());

        return new AIToolInstanceAccessDisplayDriver(
            ruleEditor,
            Options.Create(options),
            new PassThroughStringLocalizer<AIToolInstanceAccessDisplayDriver>());
    }
}
